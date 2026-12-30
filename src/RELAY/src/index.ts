import { DurableObject } from "cloudflare:workers";

export interface Env {
  RELAY_ROOM: DurableObjectNamespace<RelayRoom>;
  RELAY_AUTH_TOKEN?: string;
}

const RATE_LIMIT_WINDOW_MS = 60 * 1000;
const RATE_LIMIT_MAX_REQUESTS = 30;
const ipRateLimits = new Map<string, { count: number; resetAt: number }>();

function checkRateLimit(ip: string): number {
  const now = Date.now();
  if (ipRateLimits.size > 4096) {
    for (const [k, v] of ipRateLimits) {
      if (v.resetAt <= now) ipRateLimits.delete(k);
    }
  }
  const entry = ipRateLimits.get(ip);
  if (!entry || entry.resetAt <= now) {
    ipRateLimits.set(ip, { count: 1, resetAt: now + RATE_LIMIT_WINDOW_MS });
    return 0;
  }
  if (entry.count >= RATE_LIMIT_MAX_REQUESTS) {
    return Math.max(1, Math.ceil((entry.resetAt - now) / 1000));
  }
  entry.count += 1;
  return 0;
}

type Role = "host" | "peer";

interface SocketAttachment {
  role: Role;
  hostSecret?: string;
  replaced?: boolean;
  lastActivityAt: number;
}

const HOST_SECRET_HEADER = "X-Novora-Host-Secret";
const MAX_HOST_SECRET_LENGTH = 128;
const MAX_BINARY_FRAME_BYTES = 4 * 1024 * 1024;
const PEER_JOINED_SIGNAL = "__NOVORA_PEER_JOINED__";
const UNPAIRED_HOST_TTL_MS = 5 * 60 * 1000;
const PAIRED_IDLE_TTL_MS = 30 * 60 * 1000;
const ACTIVITY_PERSIST_INTERVAL_MS = 60 * 1000;

const textEncoder = new TextEncoder();

function constantTimeEqual(a: string, b: string): boolean {
  const bufA = textEncoder.encode(a);
  const bufB = textEncoder.encode(b);
  if (bufA.byteLength === 0 || bufB.byteLength === 0) {
    return false;
  }
  if (bufA.byteLength !== bufB.byteLength) {
    crypto.subtle.timingSafeEqual(bufA, bufA);
    return false;
  }
  return crypto.subtle.timingSafeEqual(bufA, bufB);
}

function normalizeCloseCode(code: number): number {
  if (code === 1000) return 1000;
  if (code >= 3000 && code <= 4999) return code;
  if (code >= 1001 && code <= 1014 && code !== 1004 && code !== 1005 && code !== 1006) {
    return code;
  }
  return 1000;
}

function truncateCloseReason(reason: string): string {
  if (!reason) return "";
  const bytes = textEncoder.encode(reason);
  if (bytes.byteLength <= 123) return reason;
  let end = Math.min(reason.length, 123);
  while (end > 0 && textEncoder.encode(reason.slice(0, end)).byteLength > 123) {
    end -= 1;
  }
  return reason.slice(0, end);
}

function safeClose(ws: WebSocket, code: number, reason: string): void {
  try {
    ws.close(normalizeCloseCode(code), truncateCloseReason(reason));
  } catch {
    // Ignore close errors on already-closing/closed sockets.
  }
}

export class RelayRoom extends DurableObject<Env> {
  private lastActivityAt = 0;

  override async fetch(request: Request): Promise<Response> {
    if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") {
      return new Response("Expected WebSocket", { status: 426 });
    }

    const url = new URL(request.url);
    const role: Role | null = url.pathname.endsWith("/host")
      ? "host"
      : url.pathname.endsWith("/peer")
        ? "peer"
        : null;
    if (!role) {
      return new Response("Invalid role", { status: 400 });
    }

    if (role === "host") {
      return this.handleHostUpgrade(request);
    }
    return this.handlePeerUpgrade();
  }

  override async webSocketMessage(ws: WebSocket, message: string | ArrayBuffer): Promise<void> {
    const attachment = this.readAttachment(ws);
    if (!attachment || attachment.replaced || !this.isActiveSocket(ws, attachment.role)) {
      return;
    }

    // NOVORA's relay tunnel is strictly binary; drop text frames so neither side
    // can spoof "__NOVORA_PEER_JOINED__" or inject control frames.
    if (typeof message === "string") {
      return;
    }

    const targetRole: Role = attachment.role === "host" ? "peer" : "host";

    if (message.byteLength > MAX_BINARY_FRAME_BYTES) {
      this.markReplacedAndClose(ws, 1009, "Message too big");
      this.closeRole(targetRole, 1000, "Peer frame too big");
      await this.syncAlarm(undefined, ws);
      return;
    }

    const targets = this.getActiveSockets(targetRole);
    if (targets.length === 0) {
      return;
    }

    const target = targets[0];
    try {
      target.send(message);
    } catch {
      this.markReplacedAndClose(target, 1011, "Relay send failed");
      this.markReplacedAndClose(ws, 1011, "Peer send failed");
      await this.syncAlarm(undefined, ws);
      return;
    }

    const now = Date.now();
    this.lastActivityAt = now;
    if (now - attachment.lastActivityAt >= ACTIVITY_PERSIST_INTERVAL_MS) {
      this.writeAttachment(ws, { ...attachment, lastActivityAt: now });
    }
  }

  override async webSocketClose(
    ws: WebSocket,
    code: number,
    reason: string,
    _wasClean: boolean,
  ): Promise<void> {
    const attachment = this.readAttachment(ws);
    const wasActive =
      attachment !== null &&
      !attachment.replaced &&
      this.getActiveSockets(attachment.role, ws).length === 0;

    this.markReplacedAndClose(ws, normalizeCloseCode(code), reason);

    if (wasActive && attachment) {
      const oppositeRole: Role = attachment.role === "host" ? "peer" : "host";
      const closeReason = attachment.role === "host" ? "Host disconnected" : "Peer disconnected";
      this.closeRole(oppositeRole, 1000, closeReason);
    }

    await this.syncAlarm(undefined, ws);
  }

  override async webSocketError(ws: WebSocket, _error: unknown): Promise<void> {
    const attachment = this.readAttachment(ws);
    const wasActive =
      attachment !== null &&
      !attachment.replaced &&
      this.getActiveSockets(attachment.role, ws).length === 0;

    this.markReplacedAndClose(ws, 1011, "WebSocket error");

    if (wasActive && attachment) {
      const oppositeRole: Role = attachment.role === "host" ? "peer" : "host";
      const closeReason = attachment.role === "host" ? "Host error" : "Peer error";
      this.closeRole(oppositeRole, 1011, closeReason);
    }

    await this.syncAlarm(undefined, ws);
  }

  override async alarm(): Promise<void> {
    const hosts = this.getActiveSockets("host");
    const peers = this.getActiveSockets("peer");

    if (hosts.length === 0 && peers.length === 0) {
      for (const ws of this.ctx.getWebSockets()) {
        this.markReplacedAndClose(ws, 1000, "Room idle timeout");
      }
      this.lastActivityAt = 0;
      await this.ctx.storage.deleteAlarm();
      return;
    }

    if (hosts.length > 0 && peers.length > 0) {
      let latestActivity = this.lastActivityAt;
      for (const ws of [...hosts, ...peers]) {
        const att = this.readAttachment(ws);
        if (att && att.lastActivityAt > latestActivity) {
          latestActivity = att.lastActivityAt;
        }
      }
      const now = Date.now();
      if (latestActivity > 0 && now - latestActivity < PAIRED_IDLE_TTL_MS) {
        await this.ctx.storage.setAlarm(latestActivity + PAIRED_IDLE_TTL_MS);
        return;
      }
    }

    for (const ws of this.ctx.getWebSockets()) {
      this.markReplacedAndClose(ws, 1000, "Room idle timeout");
    }
    this.lastActivityAt = 0;
    await this.ctx.storage.deleteAlarm();
  }

  private async handleHostUpgrade(request: Request): Promise<Response> {
    const rawSecret = request.headers.get(HOST_SECRET_HEADER);
    const trimmedSecret = rawSecret?.trim() ?? "";
    if (trimmedSecret.length > MAX_HOST_SECRET_LENGTH) {
      return new Response("Invalid host secret", { status: 400 });
    }
    const incomingSecret = trimmedSecret.length > 0 ? trimmedSecret : undefined;

    const existingHosts = this.getActiveSockets("host");
    if (existingHosts.length > 0) {
      const canReplace =
        Boolean(incomingSecret) &&
        existingHosts.every((existing) => {
          const att = this.readAttachment(existing);
          return Boolean(
            att?.hostSecret && incomingSecret && constantTimeEqual(att.hostSecret, incomingSecret),
          );
        });

      if (!canReplace) {
        return new Response("Host already connected for this room", { status: 409 });
      }

      for (const existing of existingHosts) {
        this.markReplacedAndClose(existing, 1000, "Replaced by new host");
      }
      this.closeRole("peer", 1000, "Host replaced");
    }

    const pair = new WebSocketPair();
    const [client, server] = Object.values(pair);
    const now = Date.now();

    this.ctx.acceptWebSocket(server, ["host"]);
    const attachment: SocketAttachment = incomingSecret
      ? { role: "host", hostSecret: incomingSecret, replaced: false, lastActivityAt: now }
      : { role: "host", replaced: false, lastActivityAt: now };
    this.writeAttachment(server, attachment);

    this.lastActivityAt = now;
    await this.syncAlarm("unpaired");

    return new Response(null, { status: 101, webSocket: client });
  }

  private async handlePeerUpgrade(): Promise<Response> {
    const activeHosts = this.getActiveSockets("host");
    if (activeHosts.length === 0) {
      return new Response("PC host not connected for this code", { status: 404 });
    }

    const activePeers = this.getActiveSockets("peer");
    if (activePeers.length > 0) {
      return new Response("Peer already connected for this room", { status: 409 });
    }

    const pair = new WebSocketPair();
    const [client, server] = Object.values(pair);
    const now = Date.now();

    this.ctx.acceptWebSocket(server, ["peer"]);
    this.writeAttachment(server, { role: "peer", replaced: false, lastActivityAt: now });

    // Only RelayRoom emits the join signal to the active host.
    const host = activeHosts[0];
    try {
      host.send(PEER_JOINED_SIGNAL);
    } catch {
      this.markReplacedAndClose(server, 1011, "Failed to notify host");
      this.markReplacedAndClose(host, 1011, "Host send failed");
      await this.syncAlarm(undefined, server);
      return new Response("Host unavailable", { status: 502 });
    }

    const hostAtt = this.readAttachment(host);
    if (hostAtt) {
      this.writeAttachment(host, { ...hostAtt, lastActivityAt: now });
    }
    this.lastActivityAt = now;
    await this.syncAlarm("paired");

    return new Response(null, { status: 101, webSocket: client });
  }

  private readAttachment(ws: WebSocket): SocketAttachment | null {
    try {
      const value = ws.deserializeAttachment() as Partial<SocketAttachment> | null;
      if (!value || (value.role !== "host" && value.role !== "peer")) {
        return null;
      }
      return {
        role: value.role,
        hostSecret: typeof value.hostSecret === "string" ? value.hostSecret : undefined,
        replaced: Boolean(value.replaced),
        lastActivityAt: typeof value.lastActivityAt === "number" ? value.lastActivityAt : 0,
      };
    } catch {
      return null;
    }
  }

  private writeAttachment(ws: WebSocket, attachment: SocketAttachment): void {
    try {
      ws.serializeAttachment(attachment);
    } catch {
      // Ignore serialization failures on closing/closed sockets.
    }
  }

  private getActiveSockets(role: Role, exclude?: WebSocket): WebSocket[] {
    return this.ctx.getWebSockets(role).filter((ws) => {
      if (exclude && ws === exclude) return false;
      if (ws.readyState !== WebSocket.OPEN) return false;
      const att = this.readAttachment(ws);
      return att !== null && att.role === role && !att.replaced;
    });
  }

  private isActiveSocket(ws: WebSocket, role: Role): boolean {
    const active = this.getActiveSockets(role);
    return active.length > 0 && active[0] === ws;
  }

  private markReplacedAndClose(ws: WebSocket, code: number, reason: string): void {
    const att = this.readAttachment(ws);
    if (att && !att.replaced) {
      this.writeAttachment(ws, { ...att, replaced: true });
    }
    safeClose(ws, code, reason);
  }

  private closeRole(role: Role, code: number, reason: string): void {
    for (const ws of this.ctx.getWebSockets(role)) {
      this.markReplacedAndClose(ws, code, reason);
    }
  }

  private async syncAlarm(forceSchedule?: "unpaired" | "paired", exclude?: WebSocket): Promise<void> {
    const hosts = this.getActiveSockets("host", exclude);
    const peers = this.getActiveSockets("peer", exclude);

    if (hosts.length === 0 && peers.length === 0) {
      this.lastActivityAt = 0;
      await this.ctx.storage.deleteAlarm();
      return;
    }

    if (hosts.length === 0 && peers.length > 0) {
      this.closeRole("peer", 1000, "Host disconnected");
      this.lastActivityAt = 0;
      await this.ctx.storage.deleteAlarm();
      return;
    }

    if (forceSchedule === "unpaired") {
      await this.ctx.storage.setAlarm(Date.now() + UNPAIRED_HOST_TTL_MS);
      return;
    }

    if (forceSchedule === "paired") {
      await this.ctx.storage.setAlarm(Date.now() + PAIRED_IDLE_TTL_MS);
      return;
    }

    const existingAlarm = await this.ctx.storage.getAlarm();
    if (existingAlarm === null) {
      const ttl = peers.length > 0 ? PAIRED_IDLE_TTL_MS : UNPAIRED_HOST_TTL_MS;
      await this.ctx.storage.setAlarm(Date.now() + ttl);
    }
  }
}

export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    const url = new URL(request.url);
    if (url.pathname === "/health") {
      return Response.json({ ok: true, service: "novora-relay" });
    }

    if (url.pathname !== "/host" && url.pathname !== "/peer") {
      return new Response("Not Found", { status: 404 });
    }

    if (request.headers.get("Origin")) {
      return new Response("Forbidden", { status: 403 });
    }

    const expectedAuth = env.RELAY_AUTH_TOKEN?.trim() ?? "";
    if (expectedAuth.length > 0) {
      const authHeader = request.headers.get("Authorization") ?? "";
      const bearer = authHeader.startsWith("Bearer ") ? authHeader.slice(7).trim() : "";
      const tokenHeader = request.headers.get("X-Novora-Relay-Token")?.trim() ?? "";
      const provided = bearer || tokenHeader;
      if (!provided || !constantTimeEqual(provided, expectedAuth)) {
        return new Response("Unauthorized", { status: 401 });
      }
    }

    const clientIp = request.headers.get("CF-Connecting-IP") ?? "unknown";
    const retryAfter = checkRateLimit(clientIp);
    if (retryAfter > 0) {
      return new Response("Too Many Requests", {
        status: 429,
        headers: { "Retry-After": String(retryAfter) },
      });
    }

    const code = url.searchParams.get("code")?.trim() ?? "";
    if (!/^[A-Za-z0-9_-]{6,64}$/.test(code)) {
      return new Response("Invalid room code", { status: 400 });
    }

    const id = env.RELAY_ROOM.idFromName(code);
    const stub = env.RELAY_ROOM.get(id);
    return stub.fetch(request);
  },
};

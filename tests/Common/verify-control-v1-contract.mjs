import fs from 'node:fs';
import path from 'node:path';

const root = path.resolve(import.meta.dirname, '..', '..');
const contract = JSON.parse(fs.readFileSync(path.join(root, 'docs/contracts/control-v1.json'), 'utf8'));

function read(rel) {
  return fs.readFileSync(path.join(root, rel), 'utf8');
}

const checks = [];
function check(platform, name, ok, detail = '') {
  checks.push({ platform, name, ok, detail });
}

// --- Windows ---
const winProto = read('src/WINDOWS/Control/NLControlProtocol.cs');
const winTrust = read('src/WINDOWS/Control/NLControlTrustServer.cs');
const winDisc = read('src/WINDOWS/Control/NLControlLanDiscovery.cs');
const winWs = read('src/WINDOWS/Control/NLControlWebSocketStream.cs');

check('WINDOWS', 'Protocol version == 1', /public const int Version = 1;/.test(winProto));
check('WINDOWS', 'USB port == 27214', /public const int Port = 27214;/.test(winProto));
check('WINDOWS', 'LAN port == 27215', /int port = 27215/.test(winTrust));
check('WINDOWS', 'Discovery port & proto', winDisc.includes('27216') && winDisc.includes(contract.discovery.protocol));
check('WINDOWS', 'MaxFrame == 65536', /MaxFrame = 65536/.test(winProto));
check('WINDOWS', 'pair.lan restricted to LAN', /Transport == "LAN" && hello\.Action == "pair\.lan"/.test(winTrust));
check('WINDOWS', 'Single-use trust.enroll', /!paired \|\| enrollmentUsed/.test(winTrust));
check('WINDOWS', 'Monotonic request.Id & code null', /request\.Id <= lastId \|\| request\.Code is not null/.test(winTrust));
check('WINDOWS', 'Relay host secret & peer joined', winWs.includes(contract.relay.hostSecretHeader) && winWs.includes(contract.relay.peerJoinedMessage));
check('WINDOWS', 'Snapshot has Acceleration & AppUpdate', winProto.includes('NLControlAcceleration?') && winProto.includes('NLControlAppUpdate?'));

// --- Linux ---
const linProto = read('src/LINUX/Control/ControlProtocol.cs');
const linSrv = read('src/LINUX/Control/LinuxControlServer.cs');

check('LINUX', 'Protocol version == 1', /public const int Version = 1;/.test(linProto));
check('LINUX', 'LAN port == 27215', /public const int Port = 27215;/.test(linProto));
check('LINUX', 'Discovery port & proto', linProto.includes('27216') && linProto.includes(contract.discovery.protocol));
check('LINUX', 'MaxFrame == 65536', /MaxFrame = 65536/.test(linProto));
check('LINUX', 'pair.lan restricted to LAN', /"LAN" => hello\.Action == "pair\.lan"/.test(linSrv));
check('LINUX', 'Monotonic request.Id & code null', /request\.Id <= lastId \|\|\s*request\.Code is not null/.test(linSrv));
check('LINUX', 'Canonical audio Pc/Disabled', linSrv.includes('"Pc"') && linSrv.includes('"Disabled"'));
check('LINUX', 'Relay host secret & peer joined', linSrv.includes(contract.relay.hostSecretHeader) && linSrv.includes(contract.relay.peerJoinedMessage));
check('LINUX', 'Snapshot has Acceleration & AppUpdate', linProto.includes('ControlAcceleration? Acceleration = null') && linProto.includes('ControlAppUpdate? AppUpdate = null'));

// --- Rust ---
const rsCtrl = read('src/RUST/src/control.rs');

check('RUST', 'Protocol version == 1', /pub const PROTOCOL_VERSION: i32 = 1;/.test(rsCtrl));
check('RUST', 'USB port == 27214', /pub const CONTROL_USB_PORT: u16 = 27214;/.test(rsCtrl));
check('RUST', 'LAN port == 27215', /pub const CONTROL_LAN_PORT: u16 = 27215;/.test(rsCtrl));
check('RUST', 'Discovery port & proto', rsCtrl.includes('27216') && rsCtrl.includes(contract.discovery.protocol));
check('RUST', 'MaxFrame == 65536', /pub const MAX_FRAME_LEN: usize = 65536;/.test(rsCtrl));
check('RUST', 'Discovery checks hex nonce & code none', rsCtrl.includes('is_ascii_hexdigit') && rsCtrl.includes('query.code.is_none()'));
check('RUST', 'pair.lan restricted to LAN', /"pair\.lan" if transport_clone == "LAN"/.test(rsCtrl));
check('RUST', 'Single-use invitation consumed', rsCtrl.includes('*guard = (String::new(), String::new(), 0);'));
check('RUST', 'Constant-time compare used', rsCtrl.includes('fn constant_time_eq') && rsCtrl.includes('constant_time_eq('));
check('RUST', 'Non-standard auth action removed', !/"auth"\s*=>/.test(rsCtrl));
check('RUST', 'Monotonic req.id & code none', rsCtrl.includes('req.id <= last_id') && rsCtrl.includes('req.code.is_some()'));
check('RUST', 'Active revocation check', rsCtrl.includes('identity.is_trusted(dev_id).await'));
check('RUST', 'Single-use trust.enroll requires paired', rsCtrl.includes('if !paired || enrollment_used'));
check('RUST', 'Canonical audio Pc/Disabled', rsCtrl.includes('value: "Pc".into()') && rsCtrl.includes('value: "Disabled".into()') && !rsCtrl.includes('value: "Mute".into()'));
check('RUST', 'Unknown actions return success: false', /no implementada en este host Rust/.test(rsCtrl));
check('RUST', 'Engines parity optional fields', rsCtrl.includes('link_can_take_over') && rsCtrl.includes('video_phase') && rsCtrl.includes('video_degraded') && rsCtrl.includes('ex_in_can_start'));
check('RUST', 'Video/audio setting actions with revision guard', rsCtrl.includes('apply_control_setting_change') && rsCtrl.includes('req_revision != current.revision') && ['applyVideoSettings','bitrate','profile','resolution','fps','audio'].every(a => rsCtrl.includes(`"${a}"`)));
check('RUST', 'Explicit truthful handlers for Android actions', ['capture','startRecording','stopRecording','file.pull.begin','network.capabilities','exin.start'].every(a => rsCtrl.includes(`"${a}"`)));
check('RUST', 'Relay wss:// implemented (parity gap)', rsCtrl.includes(contract.relay.hostSecretHeader) && rsCtrl.includes(contract.relay.peerJoinedMessage), 'KNOWN_GAP');
check('RUST', 'Full Android action set declared/handled', contract.androidClientActions.every(a => rsCtrl.includes(`"${a}"`)));

// --- Android ---
const andSvc = read('src/ANDROID/AndroidService/NLAndroidServiceControl.cs');
const andCli = read('src/WINDOWS/Control/NLControlClient.cs');
check('ANDROID', 'Uses NLControlClient (shared TLS pinning & relay)', andCli.includes('TargetHost = "NOVORA"') && andCli.includes('pair.lan') && andCli.includes('resume'));
check('ANDROID', 'Enforces USB loopback port 27214', andSvc.includes('NLControlProtocol.Port') && andSvc.includes('127.0.0.1'));

// --- Relay ---
const relayIdx = read('src/RELAY/src/index.ts');
check('RELAY', 'Host secret header matches contract', relayIdx.includes(contract.relay.hostSecretHeader));
check('RELAY', 'Peer joined signal matches contract', relayIdx.includes(contract.relay.peerJoinedMessage));
check('RELAY', 'Serves /host endpoint', relayIdx.includes('"/host"'));

// --- LinkEngine v2 DATA parity ---
const winVpn = read('src/WINDOWS/Control/NLControlVpnProtocol.cs');
const linVpn = read('src/LINUX/Control/LinuxLinkProtocol.cs');
const rsLink = read('src/RUST/src/link_engine.rs');
check('WINDOWS', 'LinkEngine v2 protocol constants', winVpn.includes('"NOVORA-LINK"') && winVpn.includes('LinkProtocolVersion = 2') && winVpn.includes('DATA|ACK'));
check('LINUX', 'LinkEngine v2 protocol constants', linVpn.includes('"NOVORA-LINK"') && linVpn.includes('Version = 2') && linVpn.includes('NOVORA-LINK|2|DATA|ACK'));
check('RUST', 'LinkEngine v2 protocol constants & port 27184', rsLink.includes('"NOVORA-LINK"') && rsLink.includes('LINK_PROTO_VERSION: u32 = 2') && rsLink.includes('NOVORA-LINK|2|DATA|ACK') && rsLink.includes('27184'));

// --- Report ---
let hardFails = 0;
let gaps = 0;
for (const c of checks) {
  const tag = c.ok ? 'PASS' : (c.detail === 'KNOWN_GAP' ? 'GAP ' : 'FAIL');
  if (!c.ok && c.detail === 'KNOWN_GAP') gaps++;
  else if (!c.ok) hardFails++;
  console.log(`[${tag}] [${c.platform}] ${c.name}`);
}
console.log(`\nSummary: ${checks.filter(c => c.ok).length} passed, ${gaps} known parity gap(s), ${hardFails} hard failure(s).`);
if (hardFails > 0) process.exit(1);

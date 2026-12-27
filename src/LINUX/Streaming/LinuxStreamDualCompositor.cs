using System.Runtime.InteropServices;
using NOVORA.Streaming;

namespace NOVORA.Linux.Streaming;

/// <summary>
/// Compositor RGBA8888 de doble pantalla (lado a lado, arriba/abajo y recuadro PiP)
/// compartido por la vista previa, LIVE (RTMP) y REC (MKV).
/// Recompone únicamente cuando alguna fuente entrega un frame nuevo o cambia el diseño.
/// </summary>
internal sealed class LinuxStreamDualCompositor
{
    // RGBA little-endian packed colors: 0xAABBGGRR
    private const uint CanvasBg = 0xFF160C07;    // #070C16
    private const uint DividerColor = 0xFF3B291E; // #1E293B
    private const uint PipBorderColor = 0xFFF5D88A; // subtle high-contrast frame

    private readonly object _gate = new();
    private byte[]? _primaryBuf;
    private byte[]? _secondaryBuf;
    private long _primarySeq;
    private long _secondarySeq;
    private int _primaryW;
    private int _primaryH;
    private int _secondaryW;
    private int _secondaryH;
    private bool _hasPrimary;
    private bool _hasSecondary;

    private byte[]? _canvas;
    private int _canvasW;
    private int _canvasH;
    private long _composedSeq;
    private string _lastLayout = "";
    private int _lastPipScale;
    private int[] _xMap = Array.Empty<int>();

    public void Reset()
    {
        lock (_gate)
        {
            _primarySeq = 0;
            _secondarySeq = 0;
            _primaryW = 0;
            _primaryH = 0;
            _secondaryW = 0;
            _secondaryH = 0;
            _hasPrimary = false;
            _hasSecondary = false;
            _lastLayout = "";
            _lastPipScale = 0;
        }
    }

    public bool TryGetComposedFrame(
        NLStreamFrameProvider primaryProvider,
        NLStreamFrameProvider secondaryProvider,
        string layout,
        int pipScalePercent,
        ref long callerSequence,
        ref byte[]? callerBuffer,
        out int width,
        out int height,
        out bool updated)
    {
        string normalizedLayout = NormalizeLayout(layout);
        int clampedPip = Math.Clamp(pipScalePercent, 15, 50);

        lock (_gate)
        {
            bool pOk = primaryProvider(ref _primarySeq, ref _primaryBuf, out int pw, out int ph, out bool pUpd) &&
                       _primaryBuf is not null && pw >= 2 && ph >= 2;
            bool sOk = secondaryProvider(ref _secondarySeq, ref _secondaryBuf, out int sw, out int sh, out bool sUpd) &&
                       _secondaryBuf is not null && sw >= 2 && sh >= 2;

            bool presenceChanged = (pOk != _hasPrimary) || (sOk != _hasSecondary);
            bool sizeChanged = (pOk && (pw != _primaryW || ph != _primaryH)) ||
                               (sOk && (sw != _secondaryW || sh != _secondaryH));
            bool styleChanged = !string.Equals(_lastLayout, normalizedLayout, StringComparison.Ordinal) ||
                                _lastPipScale != clampedPip;

            _hasPrimary = pOk;
            _hasSecondary = sOk;
            if (pOk) { _primaryW = pw; _primaryH = ph; }
            if (sOk) { _secondaryW = sw; _secondaryH = sh; }

            if (!pOk && !sOk)
            {
                width = 0;
                height = 0;
                updated = false;
                return false;
            }

            bool needRecompose = _composedSeq == 0 || pUpd || sUpd || presenceChanged || sizeChanged || styleChanged;
            if (needRecompose)
            {
                ResolveCanvasSize(normalizedLayout, pOk ? _primaryW : _secondaryW, pOk ? _primaryH : _secondaryH, out int cw, out int ch);
                int requiredBytes = checked(cw * ch * 4);
                if (_canvas is null || _canvas.Length != requiredBytes)
                    _canvas = new byte[requiredBytes];
                _canvasW = cw;
                _canvasH = ch;

                ComposeIntoCanvas(normalizedLayout, clampedPip);
                _lastLayout = normalizedLayout;
                _lastPipScale = clampedPip;
                _composedSeq++;
            }

            width = _canvasW;
            height = _canvasH;
            int totalBytes = _canvas!.Length;

            if (callerSequence == _composedSeq && callerBuffer is not null && callerBuffer.Length >= totalBytes)
            {
                updated = false;
                return true;
            }

            if (callerBuffer is null || callerBuffer.Length < totalBytes)
                callerBuffer = new byte[totalBytes];

            Buffer.BlockCopy(_canvas, 0, callerBuffer, 0, totalBytes);
            callerSequence = _composedSeq;
            updated = true;
            return true;
        }
    }

    private static string NormalizeLayout(string? layout) => layout?.Trim().ToLowerInvariant() switch
    {
        "pip-br" => "pip-br",
        "pip-bl" => "pip-bl",
        "top-bottom" => "top-bottom",
        _ => "side-by-side"
    };

    private static void ResolveCanvasSize(string layout, int refW, int refH, out int width, out int height)
    {
        if (layout is "side-by-side" or "top-bottom")
        {
            width = 1920;
            height = 1080;
            return;
        }

        int w = refW >= 2 ? refW : 1280;
        int h = refH >= 2 ? refH : 720;
        if (w > 1920 || h > 1080)
        {
            double scale = Math.Min(1920.0 / w, 1080.0 / h);
            w = (int)Math.Round(w * scale);
            h = (int)Math.Round(h * scale);
        }
        width = Math.Max(2, Math.Min(1920, w) & ~1);
        height = Math.Max(2, Math.Min(1080, h) & ~1);
    }

    private void ComposeIntoCanvas(string layout, int pipScalePercent)
    {
        Span<uint> dst = MemoryMarshal.Cast<byte, uint>(_canvas.AsSpan());
        dst.Fill(CanvasBg);

        if (layout == "side-by-side")
        {
            const int divider = 2;
            int leftW = (_canvasW - divider) / 2;
            int rightX = leftW + divider;
            int rightW = _canvasW - rightX;

            if (_hasPrimary && _primaryBuf is not null)
                BlitFit(_primaryBuf, _primaryW, _primaryH, dst, _canvasW, _canvasH, 0, 0, leftW, _canvasH);
            if (_hasSecondary && _secondaryBuf is not null)
                BlitFit(_secondaryBuf, _secondaryW, _secondaryH, dst, _canvasW, _canvasH, rightX, 0, rightW, _canvasH);

            FillRect(dst, _canvasW, _canvasH, leftW, 0, divider, _canvasH, DividerColor);
            return;
        }

        if (layout == "top-bottom")
        {
            const int divider = 2;
            int topH = (_canvasH - divider) / 2;
            int botY = topH + divider;
            int botH = _canvasH - botY;

            if (_hasPrimary && _primaryBuf is not null)
                BlitFit(_primaryBuf, _primaryW, _primaryH, dst, _canvasW, _canvasH, 0, 0, _canvasW, topH);
            if (_hasSecondary && _secondaryBuf is not null)
                BlitFit(_secondaryBuf, _secondaryW, _secondaryH, dst, _canvasW, _canvasH, 0, botY, _canvasW, botH);

            FillRect(dst, _canvasW, _canvasH, 0, topH, _canvasW, divider, DividerColor);
            return;
        }

        // PiP (pip-br / pip-bl)
        if (_hasPrimary && _primaryBuf is not null)
            BlitFit(_primaryBuf, _primaryW, _primaryH, dst, _canvasW, _canvasH, 0, 0, _canvasW, _canvasH);

        if (_hasSecondary && _secondaryBuf is not null)
        {
            int margin = Math.Max(12, Math.Min(_canvasW, _canvasH) / 45);
            int maxPipW = Math.Max(120, (int)Math.Round(_canvasW * (pipScalePercent / 100.0)));
            int maxPipH = Math.Max(90, (int)Math.Round(_canvasH * (pipScalePercent / 100.0)));
            double scale = Math.Min((double)maxPipW / _secondaryW, (double)maxPipH / _secondaryH);
            int pipW = Math.Max(64, Math.Min(_canvasW - margin * 2, (int)Math.Round(_secondaryW * scale)));
            int pipH = Math.Max(48, Math.Min(_canvasH - margin * 2, (int)Math.Round(_secondaryH * scale)));

            int pipX = layout == "pip-bl" ? margin : _canvasW - pipW - margin;
            int pipY = _canvasH - pipH - margin;

            // Crisp 2px border around PiP
            const int b = 2;
            FillRect(dst, _canvasW, _canvasH, pipX - b, pipY - b, pipW + b * 2, pipH + b * 2, PipBorderColor);
            BlitExact(_secondaryBuf, _secondaryW, _secondaryH, dst, _canvasW, _canvasH, pipX, pipY, pipW, pipH);
        }
    }

    private void BlitFit(
        byte[] srcBytes, int srcW, int srcH,
        Span<uint> dst, int dstW, int dstH,
        int boxX, int boxY, int boxW, int boxH)
    {
        if (srcW <= 0 || srcH <= 0 || boxW <= 0 || boxH <= 0) return;
        double scale = Math.Min((double)boxW / srcW, (double)boxH / srcH);
        int fitW = Math.Max(1, Math.Min(boxW, (int)Math.Round(srcW * scale)));
        int fitH = Math.Max(1, Math.Min(boxH, (int)Math.Round(srcH * scale)));
        int offX = boxX + (boxW - fitW) / 2;
        int offY = boxY + (boxH - fitH) / 2;
        BlitExact(srcBytes, srcW, srcH, dst, dstW, dstH, offX, offY, fitW, fitH);
    }

    private void BlitExact(
        byte[] srcBytes, int srcW, int srcH,
        Span<uint> dst, int dstW, int dstH,
        int dstX, int dstY, int drawW, int drawH)
    {
        int srcPixelsNeeded = checked(srcW * srcH);
        if (srcBytes.Length < srcPixelsNeeded * 4) return;
        ReadOnlySpan<uint> src = MemoryMarshal.Cast<byte, uint>(srcBytes.AsSpan(0, srcPixelsNeeded * 4));

        if (srcW == drawW && srcH == drawH && dstX >= 0 && dstY >= 0 && dstX + drawW <= dstW && dstY + drawH <= dstH)
        {
            for (int y = 0; y < drawH; y++)
            {
                src.Slice(y * srcW, drawW).CopyTo(dst.Slice((dstY + y) * dstW + dstX, drawW));
            }
            return;
        }

        if (_xMap.Length < drawW)
            _xMap = new int[drawW];
        for (int x = 0; x < drawW; x++)
            _xMap[x] = Math.Min(srcW - 1, (int)((long)x * srcW / drawW));

        int startY = Math.Max(0, -dstY);
        int endY = Math.Min(drawH, dstH - dstY);
        int startX = Math.Max(0, -dstX);
        int endX = Math.Min(drawW, dstW - dstX);

        int[] xMap = _xMap;
        byte[]? canvasBytes = _canvas;
        if (canvasBytes is not null && (long)(endY - startY) * (endX - startX) >= 200_000)
        {
            Parallel.For(startY, endY, y =>
            {
                int sy = Math.Min(srcH - 1, (int)((long)y * srcH / drawH));
                ReadOnlySpan<uint> srcRow = MemoryMarshal.Cast<byte, uint>(srcBytes.AsSpan(sy * srcW * 4, srcW * 4));
                Span<uint> dstRow = MemoryMarshal.Cast<byte, uint>(canvasBytes.AsSpan((dstY + y) * dstW * 4, dstW * 4));
                for (int x = startX; x < endX; x++)
                    dstRow[dstX + x] = srcRow[xMap[x]];
            });
            return;
        }

        for (int y = startY; y < endY; y++)
        {
            int sy = Math.Min(srcH - 1, (int)((long)y * srcH / drawH));
            ReadOnlySpan<uint> srcRow = src.Slice(sy * srcW, srcW);
            Span<uint> dstRow = dst.Slice((dstY + y) * dstW + dstX, drawW);
            for (int x = startX; x < endX; x++)
                dstRow[x] = srcRow[xMap[x]];
        }
    }

    private static void FillRect(Span<uint> dst, int dstW, int dstH, int x, int y, int w, int h, uint color)
    {
        int x0 = Math.Max(0, x);
        int y0 = Math.Max(0, y);
        int x1 = Math.Min(dstW, x + w);
        int y1 = Math.Min(dstH, y + h);
        int spanW = x1 - x0;
        if (spanW <= 0 || y1 <= y0) return;

        for (int row = y0; row < y1; row++)
            dst.Slice(row * dstW + x0, spanW).Fill(color);
    }
}

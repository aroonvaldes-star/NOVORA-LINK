namespace NOVORA.Linux.VisionEngine;

internal enum LinuxVisionOverlayAction
{
    None = 0,
    ToggleAudioMute,
    Capture,
    ToggleRecording,
    ToggleFullscreen,
    Close,
    AndroidBack,
    AndroidHome,
    AndroidRecents
}

internal readonly record struct LinuxOverlayRect(float X, float Y, float W, float H)
{
    public bool Contains(float px, float py) => px >= X && px <= X + W && py >= Y && py <= Y + H;
}

internal readonly record struct LinuxOverlayButton(
    LinuxVisionOverlayAction Action,
    LinuxOverlayRect Rect,
    string Label,
    bool Active,
    bool Danger);

/// <summary>
/// Pure geometry, hover-expansion animation, and hit-testing controller for the
/// compact-to-expanded top and bottom VisionEngine overlay bars.
/// </summary>
internal sealed class LinuxVisionOverlayBars
{
    public const float CompactHeight = 8f;
    public const float ExpandedHeight = 40f;
    public const float TriggerHeight = 16f;
    public const long AnimationDurationMs = 160;
    public const long CollapseDelayMs = 180;

    private bool _topHovered;
    private bool _bottomHovered;
    private long _topCollapseAtMs;
    private long _bottomCollapseAtMs;
    private float _topStartProgress;
    private float _bottomStartProgress;
    private float _topTargetProgress;
    private float _bottomTargetProgress;
    private long _topAnimStartMs;
    private long _bottomAnimStartMs;

    public float TopProgress { get; private set; }
    public float BottomProgress { get; private set; }
    public bool TopExpanded => _topTargetProgress > 0.5f || TopProgress > 0.25f;
    public bool BottomExpanded => _bottomTargetProgress > 0.5f || BottomProgress > 0.25f;
    public LinuxVisionOverlayAction HoveredAction { get; private set; }
    public LinuxVisionOverlayAction PressedAction { get; private set; }

    public bool IsAudioMuted { get; set; }
    public bool IsRecording { get; set; }
    public bool IsFullscreen { get; set; }
    public string StatusText { get; set; } = "VisionEngine";
    public string VideoInfoText { get; set; } = string.Empty;

    public float CurrentTopHeight => Lerp(CompactHeight, ExpandedHeight, TopProgress);
    public float CurrentBottomHeight => Lerp(CompactHeight, ExpandedHeight, BottomProgress);

    public bool IsAnimating(long nowMs) =>
        Math.Abs(TopProgress - _topTargetProgress) > 0.001f ||
        Math.Abs(BottomProgress - _bottomTargetProgress) > 0.001f ||
        (_topCollapseAtMs > 0 && nowMs < _topCollapseAtMs) ||
        (_bottomCollapseAtMs > 0 && nowMs < _bottomCollapseAtMs);

    public bool UpdatePointer(float x, float y, float windowWidth, float windowHeight, long nowMs)
    {
        if (windowWidth <= 0 || windowHeight <= 0)
            return false;

        float topZone = TopExpanded ? Math.Max(ExpandedHeight, CurrentTopHeight) : TriggerHeight;
        float bottomZone = BottomExpanded ? Math.Max(ExpandedHeight, CurrentBottomHeight) : TriggerHeight;

        bool inTop = y >= 0 && y <= topZone;
        bool inBottom = !inTop && y >= windowHeight - bottomZone && y <= windowHeight;

        bool changed = UpdateBarHover(isTop: true, inTop, nowMs);
        changed |= UpdateBarHover(isTop: false, inBottom, nowMs);

        LinuxVisionOverlayAction nextHover = LinuxVisionOverlayAction.None;
        if (inTop && TopProgress > 0.5f)
            nextHover = HitTestButtons(ComputeTopButtons(windowWidth, CurrentTopHeight), x, y);
        else if (inBottom && BottomProgress > 0.5f)
            nextHover = HitTestButtons(ComputeBottomButtons(windowWidth, windowHeight, CurrentBottomHeight), x, y);

        if (nextHover != HoveredAction)
        {
            HoveredAction = nextHover;
            changed = true;
        }
        return changed;
    }

    public bool PointerLeave(long nowMs)
    {
        bool changed = UpdateBarHover(isTop: true, hovered: false, nowMs);
        changed |= UpdateBarHover(isTop: false, hovered: false, nowMs);
        if (HoveredAction != LinuxVisionOverlayAction.None)
        {
            HoveredAction = LinuxVisionOverlayAction.None;
            changed = true;
        }
        if (PressedAction != LinuxVisionOverlayAction.None)
        {
            PressedAction = LinuxVisionOverlayAction.None;
            changed = true;
        }
        return changed;
    }

    public (bool Changed, bool StillAnimating) StepAnimation(long nowMs)
    {
        bool changed = false;

        if (_topCollapseAtMs > 0 && nowMs >= _topCollapseAtMs)
        {
            long startedAt = _topCollapseAtMs;
            _topCollapseAtMs = 0;
            StartTransition(isTop: true, target: 0f, startedAt);
            changed = true;
        }
        if (_bottomCollapseAtMs > 0 && nowMs >= _bottomCollapseAtMs)
        {
            long startedAt = _bottomCollapseAtMs;
            _bottomCollapseAtMs = 0;
            StartTransition(isTop: false, target: 0f, startedAt);
            changed = true;
        }

        float nextTop = EvaluateProgress(_topStartProgress, _topTargetProgress, _topAnimStartMs, nowMs);
        if (Math.Abs(nextTop - TopProgress) > 0.0005f)
        {
            TopProgress = nextTop;
            changed = true;
        }

        float nextBottom = EvaluateProgress(_bottomStartProgress, _bottomTargetProgress, _bottomAnimStartMs, nowMs);
        if (Math.Abs(nextBottom - BottomProgress) > 0.0005f)
        {
            BottomProgress = nextBottom;
            changed = true;
        }

        return (changed, IsAnimating(nowMs));
    }

    public bool HandleButton(
        byte button,
        bool down,
        float x,
        float y,
        float windowWidth,
        float windowHeight,
        long nowMs,
        out LinuxVisionOverlayAction triggeredAction)
    {
        triggeredAction = LinuxVisionOverlayAction.None;
        if (button != 1 || windowWidth <= 0 || windowHeight <= 0)
            return false;

        UpdatePointer(x, y, windowWidth, windowHeight, nowMs);

        bool inTop = y >= 0 && y <= CurrentTopHeight;
        bool inBottom = y >= windowHeight - CurrentBottomHeight && y <= windowHeight;

        if (down)
        {
            if (inTop && TopProgress > 0.5f)
            {
                PressedAction = HitTestButtons(ComputeTopButtons(windowWidth, CurrentTopHeight), x, y);
                return true;
            }
            if (inBottom && BottomProgress > 0.5f)
            {
                PressedAction = HitTestButtons(ComputeBottomButtons(windowWidth, windowHeight, CurrentBottomHeight), x, y);
                return true;
            }
            return inTop || inBottom;
        }

        if (PressedAction != LinuxVisionOverlayAction.None)
        {
            LinuxVisionOverlayAction pressed = PressedAction;
            PressedAction = LinuxVisionOverlayAction.None;
            LinuxVisionOverlayAction releasedOn = LinuxVisionOverlayAction.None;
            if (inTop && TopProgress > 0.5f)
                releasedOn = HitTestButtons(ComputeTopButtons(windowWidth, CurrentTopHeight), x, y);
            else if (inBottom && BottomProgress > 0.5f)
                releasedOn = HitTestButtons(ComputeBottomButtons(windowWidth, windowHeight, CurrentBottomHeight), x, y);

            if (releasedOn == pressed)
                triggeredAction = pressed;
            return true;
        }

        return inTop || inBottom;
    }

    public IReadOnlyList<LinuxOverlayButton> ComputeTopButtons(float windowWidth, float barHeight)
    {
        float btnH = Math.Min(26f, Math.Max(18f, barHeight - 12f));
        float y = (barHeight - btnH) / 2f;
        const float gap = 6f;
        const float rightPad = 10f;

        (LinuxVisionOverlayAction Action, string Label, float Width, bool Active, bool Danger)[] defs =
        [
            (LinuxVisionOverlayAction.ToggleAudioMute, IsAudioMuted ? "MUTE" : "AUDIO", 56f, IsAudioMuted, false),
            (LinuxVisionOverlayAction.Capture, "CAP", 42f, false, false),
            (LinuxVisionOverlayAction.ToggleRecording, IsRecording ? "STOP" : "REC", 48f, IsRecording, IsRecording),
            (LinuxVisionOverlayAction.ToggleFullscreen, IsFullscreen ? "WIN" : "FULL", 48f, IsFullscreen, false),
            (LinuxVisionOverlayAction.Close, "X", 28f, false, true)
        ];

        float totalW = 0f;
        foreach (var d in defs) totalW += d.Width;
        totalW += gap * (defs.Length - 1);

        float x = Math.Max(10f, windowWidth - rightPad - totalW);
        var list = new LinuxOverlayButton[defs.Length];
        for (int i = 0; i < defs.Length; i++)
        {
            var d = defs[i];
            list[i] = new LinuxOverlayButton(d.Action, new LinuxOverlayRect(x, y, d.Width, btnH), d.Label, d.Active, d.Danger);
            x += d.Width + gap;
        }
        return list;
    }

    public IReadOnlyList<LinuxOverlayButton> ComputeBottomButtons(float windowWidth, float windowHeight, float barHeight)
    {
        float btnH = Math.Min(26f, Math.Max(18f, barHeight - 12f));
        float barTop = windowHeight - barHeight;
        float y = barTop + (barHeight - btnH) / 2f;
        const float gap = 12f;

        (LinuxVisionOverlayAction Action, string Label, float Width)[] defs =
        [
            (LinuxVisionOverlayAction.AndroidBack, "< ATRAS", 74f),
            (LinuxVisionOverlayAction.AndroidHome, "O INICIO", 80f),
            (LinuxVisionOverlayAction.AndroidRecents, "[] RECIENTES", 104f)
        ];

        float totalW = 0f;
        foreach (var d in defs) totalW += d.Width;
        totalW += gap * (defs.Length - 1);

        float x = Math.Max(10f, (windowWidth - totalW) / 2f);
        var list = new LinuxOverlayButton[defs.Length];
        for (int i = 0; i < defs.Length; i++)
        {
            var d = defs[i];
            list[i] = new LinuxOverlayButton(d.Action, new LinuxOverlayRect(x, y, d.Width, btnH), d.Label, false, false);
            x += d.Width + gap;
        }
        return list;
    }

    private bool UpdateBarHover(bool isTop, bool hovered, long nowMs)
    {
        ref bool currentHover = ref (isTop ? ref _topHovered : ref _bottomHovered);
        ref long collapseAt = ref (isTop ? ref _topCollapseAtMs : ref _bottomCollapseAtMs);
        float target = isTop ? _topTargetProgress : _bottomTargetProgress;

        if (hovered)
        {
            bool changed = !currentHover || collapseAt != 0;
            currentHover = true;
            collapseAt = 0;
            if (target < 0.5f)
            {
                StartTransition(isTop, 1f, nowMs);
                changed = true;
            }
            return changed;
        }

        if (!currentHover)
            return false;

        currentHover = false;
        if (target > 0.5f && collapseAt == 0)
        {
            collapseAt = nowMs + CollapseDelayMs;
            return true;
        }
        return false;
    }

    private void StartTransition(bool isTop, float target, long nowMs)
    {
        if (isTop)
        {
            _topStartProgress = TopProgress;
            _topTargetProgress = target;
            _topAnimStartMs = nowMs;
        }
        else
        {
            _bottomStartProgress = BottomProgress;
            _bottomTargetProgress = target;
            _bottomAnimStartMs = nowMs;
        }
    }

    private static float EvaluateProgress(float start, float target, long startMs, long nowMs)
    {
        if (Math.Abs(start - target) < 0.0005f)
            return target;
        long elapsed = Math.Max(0, nowMs - startMs);
        if (elapsed >= AnimationDurationMs)
            return target;
        float t = elapsed / (float)AnimationDurationMs;
        float eased = 1f - MathF.Pow(1f - t, 3f); // Cubic ease-out
        return Lerp(start, target, eased);
    }

    private static LinuxVisionOverlayAction HitTestButtons(IReadOnlyList<LinuxOverlayButton> buttons, float x, float y)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            if (buttons[i].Rect.Contains(x, y))
                return buttons[i].Action;
        }
        return LinuxVisionOverlayAction.None;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0f, 1f);
}

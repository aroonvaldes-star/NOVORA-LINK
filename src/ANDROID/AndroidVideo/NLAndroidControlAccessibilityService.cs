using Android.AccessibilityServices;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views.Accessibility;
using NOVORA.Control;
using Android.Provider;

namespace NOVORA.AndroidVideo;

[Service(Name = "com.linkcontrol.novora.ControlAccessibilityService", Exported = true,
    Permission = "android.permission.BIND_ACCESSIBILITY_SERVICE")]
[IntentFilter(["android.accessibilityservice.AccessibilityService"])]
[MetaData("android.accessibilityservice", Resource = "@xml/novora_accessibility")]
public sealed class NLAndroidControlAccessibilityService : AccessibilityService
{
    private static readonly object Gate = new();
    private static readonly Handler MainHandler = new(Looper.MainLooper!);
    private static WeakReference<NLAndroidControlAccessibilityService>? _current;
    private readonly Dictionary<ulong, PointerGesture> _pointers = [];

    protected override void OnServiceConnected()
    {
        base.OnServiceConnected();
        lock (Gate) _current = new(this);
    }

    public override void OnAccessibilityEvent(AccessibilityEvent? e) { }
    public override void OnInterrupt() { }

    public override void OnDestroy()
    {
        ResetPointers();
        lock (Gate)
        {
            if (_current is not null && _current.TryGetTarget(out var service) && ReferenceEquals(service, this))
                _current = null;
        }
        base.OnDestroy();
    }

    public static Task ExecuteAsync(NLControlInputCommand command, CancellationToken cancellationToken)
    {
        NLAndroidControlAccessibilityService service;
        lock (Gate)
        {
            if (_current is null || !_current.TryGetTarget(out service!))
                throw new InvalidOperationException("Activa Control de NOVORA en Accesibilidad de Android.");
        }
        return service.ExecuteOnMainAsync(command, cancellationToken);
    }

    public static async Task<NLControlInputResponse?> ExecuteWithResponseAsync(
        NLControlInputCommand command, CancellationToken cancellationToken)
    {
        if (command.Type is 12 or 13 or 14)
        {
            return new NLControlInputResponse(
                NLControlInputResponse.InputErrorType,
                Text: "ExInEngine requiere conexión ADB (USB o Wi-Fi ADB); Accesibilidad Android no soporta UHID.");
        }

        NLAndroidControlAccessibilityService service;
        lock (Gate)
        {
            if (_current is null || !_current.TryGetTarget(out service!))
            {
                return new NLControlInputResponse(
                    NLControlInputResponse.InputErrorType,
                    Text: "Activa Control de NOVORA en Accesibilidad de Android.");
            }
        }

        if (command.Type == 8)
            return await service.ReadClipboardOnMainAsync(command.CopyKey == 1, cancellationToken);

        await service.ExecuteOnMainAsync(command, cancellationToken);
        return command.Type == 9
            ? new NLControlInputResponse(NLControlInputResponse.ClipboardAckType, Sequence: command.Sequence)
            : null;
    }

    public static Task ResetPointersAsync(CancellationToken cancellationToken)
    {
        NLAndroidControlAccessibilityService service;
        lock (Gate)
        {
            if (_current is null || !_current.TryGetTarget(out service!))
                return Task.CompletedTask;
        }
        return service.ResetPointersOnMainAsync(cancellationToken);
    }

    public static bool IsEnabled(Context context)
    {
        string component = new ComponentName(context,
            Java.Lang.Class.FromType(typeof(NLAndroidControlAccessibilityService)))
            .FlattenToString();
        string? enabled = Settings.Secure.GetString(
            context.ContentResolver, Settings.Secure.EnabledAccessibilityServices);
        return enabled?.Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Any(value => string.Equals(value, component, StringComparison.OrdinalIgnoreCase)) == true;
    }

    private async Task ExecuteOnMainAsync(NLControlInputCommand command, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using CancellationTokenRegistration registration =
            cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        MainHandler.Post(() =>
        {
            try
            {
                Execute(command, completion);
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        });
        await completion.Task.ConfigureAwait(false);
    }

    private async Task ResetPointersOnMainAsync(CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using CancellationTokenRegistration registration =
            cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        MainHandler.Post(() =>
        {
            ResetPointers();
            completion.TrySetResult();
        });
        await completion.Task.ConfigureAwait(false);
    }

    private async Task<NLControlInputResponse?> ReadClipboardOnMainAsync(
        bool copyFocusedSelection, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<NLControlInputResponse?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using CancellationTokenRegistration registration =
            cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        MainHandler.Post(() =>
        {
            try
            {
                long? beforeTimestamp = GetClipboardTimestamp();
                string? selectedText = null;
                bool copied = copyFocusedSelection && TryCopyFocusedSelection(out selectedText);
                if (copied)
                {
                    // PerformAction(Action.Copy) updates the target app's PrimaryClip asynchronously across IPC.
                    MainHandler.PostDelayed(() =>
                    {
                        try { completion.TrySetResult(ReadClipboardResponse(selectedText, beforeTimestamp, copyAttempted: true)); }
                        catch (Exception ex) { completion.TrySetException(ex); }
                    }, 60);
                    return;
                }
                completion.TrySetResult(ReadClipboardResponse(selectedText, beforeTimestamp, copyAttempted: copyFocusedSelection));
            }
            catch (Exception ex) { completion.TrySetException(ex); }
        });
        return await completion.Task.ConfigureAwait(false);
    }

    private void ResetPointers()
    {
        foreach (PointerGesture pointer in _pointers.Values)
            pointer.Stroke.Dispose();
        _pointers.Clear();
    }

    private void Execute(NLControlInputCommand command, TaskCompletionSource completion)
    {
        switch (command.Type)
        {
            case 0:
            case 4:
                ExecuteKey(command);
                completion.SetResult();
                return;
            case 1:
                SetFocusedText(command.Text ?? string.Empty);
                completion.SetResult();
                return;
            case 2:
                ExecuteTouch(command, completion);
                return;
            case 3:
                ExecuteScroll(command, completion);
                return;
            case 5:
                RequireGlobalAction(GlobalAction.Notifications, "panel de notificaciones");
                completion.SetResult();
                return;
            case 6:
                RequireGlobalAction(GlobalAction.QuickSettings, "ajustes rápidos");
                completion.SetResult();
                return;
            case 7:
                RequireGlobalAction(GlobalAction.Back, "cerrar paneles");
                completion.SetResult();
                return;
            case 9:
                SetClipboard(command.Text ?? string.Empty);
                if (command.Paste) PasteOrSetFocusedText(command.Text ?? string.Empty);
                completion.SetResult();
                return;
            case 15:
                StartActivity(new Intent(Android.Provider.Settings.ActionHardKeyboardSettings)
                    .AddFlags(ActivityFlags.NewTask));
                completion.SetResult();
                return;
            case 16:
                StartApp(command.Name);
                completion.SetResult();
                return;
            case 17:
                completion.SetResult();
                return;
            case 22:
                if (!string.IsNullOrWhiteSpace(command.Text))
                    Android.Media.MediaScannerConnection.ScanFile(this, [command.Text], null, null);
                completion.SetResult();
                return;
            default:
                throw new NotSupportedException($"La orden de control {command.Type} no está disponible en LINK Control.");
        }
    }

    private void ExecuteKey(NLControlInputCommand command)
    {
        // SDL/AppControl sends both edges. Execute key-down (including repeats), never key-up twice.
        if (command.KeyAction != 0) return;
        if (command.Keycode is 57 or 58 or 59 or 60 or 113 or 114 or 117 or 118) return;
        if (TryExecuteEditingKey(command)) return;
        if (command.Keycode == 67)
        {
            EditFocusedText("\b");
            return;
        }
        if (command.Keycode == 112)
        {
            EditFocusedText("\u007f");
            return;
        }
        if (command.Keycode == 66)
        {
            using AccessibilityNodeInfo? node = RootInActiveWindow?.FindFocus(NodeFocus.Input);
            if (node is null || !node.PerformAction((Android.Views.Accessibility.Action)16908372))
                throw new InvalidOperationException("El campo activo no aceptó Enter.");
            return;
        }
        if (command.Keycode == 23)
        {
            using AccessibilityNodeInfo? root = RootInActiveWindow;
            using AccessibilityNodeInfo? focused = root?.FindFocus(NodeFocus.Accessibility) ?? root?.FindFocus(NodeFocus.Input);
            if (focused is null || !focused.PerformAction(Android.Views.Accessibility.Action.Click))
                throw new InvalidOperationException("El elemento enfocado no aceptó Seleccionar/Click.");
            return;
        }
        GlobalAction? action = command.Keycode switch
        {
            3 => GlobalAction.Home,
            4 or 111 => GlobalAction.Back,
            187 => GlobalAction.Recents,
            _ when command.Type == 4 => GlobalAction.Back,
            _ => null
        };
        if (action is null)
            throw new NotSupportedException($"Android no permite inyectar la tecla {command.Keycode} desde Accesibilidad.");
        RequireGlobalAction(action.Value, "tecla global");
    }

    private bool TryExecuteEditingKey(NLControlInputCommand command)
    {
        bool control = (command.MetaState & 0x1000) != 0;
        bool shift = (command.MetaState & 1) != 0;
        if (command.Keycode is not (19 or 20 or 21 or 22 or 61 or 92 or 93 or 122 or 123) &&
            !(control && command.Keycode is 29 or 31 or 50 or 52)) return false;
        using AccessibilityNodeInfo? root = RootInActiveWindow;
        using AccessibilityNodeInfo? focused = root?.FindFocus(NodeFocus.Input) ?? root?.FindFocus(NodeFocus.Accessibility);
        if (focused is null) throw new InvalidOperationException("Android no expuso un elemento enfocado para esta tecla.");
        if (command.Keycode == 61 || !focused.Editable && command.Keycode is 19 or 20 or 21 or 22)
        {
            var direction = command.Keycode switch
            {
                19 => Android.Views.FocusSearchDirection.Up,
                20 => Android.Views.FocusSearchDirection.Down,
                21 => Android.Views.FocusSearchDirection.Left,
                22 => Android.Views.FocusSearchDirection.Right,
                _ => shift ? Android.Views.FocusSearchDirection.Backward : Android.Views.FocusSearchDirection.Forward
            };
            using AccessibilityNodeInfo? next = focused.FocusSearch(direction);
            if (next is null || !next.PerformAction(Android.Views.Accessibility.Action.Focus))
                throw new InvalidOperationException("La aplicación Android no permite mover el foco en esa dirección.");
            return true;
        }
        if (control && command.Keycode is 31 or 50 or 52)
        {
            var action = command.Keycode switch
            {
                31 => Android.Views.Accessibility.Action.Copy,
                50 => Android.Views.Accessibility.Action.Paste,
                _ => Android.Views.Accessibility.Action.Cut
            };
            if (!focused.PerformAction(action)) throw new InvalidOperationException("El campo Android rechazó el atajo de edición.");
            return true;
        }
        string text = NLControlAndroidInput.GetEditableText(focused.Text?.ToString(), focused.HintText?.ToString(), focused.ShowingHintText);
        (int start, int end) = control && command.Keycode == 29
            ? (0, text.Length)
            : NLAndroidKeyboardEditing.Move(text, focused.TextSelectionStart, focused.TextSelectionEnd, command.Keycode, command.MetaState);
        if (!SetNodeSelection(focused, start, end)) throw new InvalidOperationException("El campo Android rechazó el movimiento del cursor.");
        return true;
    }

    private static bool SetNodeSelection(AccessibilityNodeInfo node, int start, int end)
    {
        using var arguments = new Bundle();
        arguments.PutInt(AccessibilityNodeInfo.ActionArgumentSelectionStartInt, start);
        arguments.PutInt(AccessibilityNodeInfo.ActionArgumentSelectionEndInt, end);
        return node.PerformAction(Android.Views.Accessibility.Action.SetSelection, arguments);
    }

    private void ExecuteTouch(NLControlInputCommand command, TaskCompletionSource completion)
    {
        PointF point = Scale(command);
        if (command.MotionAction is 0 or 5)
        {
            if (_pointers.Remove(command.PointerId, out PointerGesture? previous))
                previous.Stroke.Dispose();
            GestureDescription.StrokeDescription stroke = CreateStroke(point, point, 1, true);
            _pointers[command.PointerId] = new PointerGesture(point, stroke);
            DispatchStroke(stroke, completion);
            return;
        }
        if (command.MotionAction == 2)
        {
            if (!_pointers.TryGetValue(command.PointerId, out PointerGesture? pointer))
            {
                GestureDescription.StrokeDescription initial = CreateStroke(point, point, 1, true);
                _pointers[command.PointerId] = new PointerGesture(point, initial);
                DispatchStroke(initial, completion);
                return;
            }

            using Android.Graphics.Path continuationPath = CreatePath(pointer.Point, point);
            GestureDescription.StrokeDescription continuation = pointer.Stroke.ContinueStroke(
                continuationPath, 0, 8, true)
                ?? throw new InvalidOperationException("Android no continuó el gesto de NOVORA.");
            pointer.Stroke.Dispose();
            _pointers[command.PointerId] = new PointerGesture(point, continuation);
            DispatchStroke(continuation, completion);
            return;
        }
        if (command.MotionAction is not (1 or 6))
        {
            if (_pointers.Remove(command.PointerId, out PointerGesture? cancelled))
                cancelled.Stroke.Dispose();
            completion.SetResult();
            return;
        }

        if (!_pointers.Remove(command.PointerId, out PointerGesture? active))
        {
            DispatchPath(point, point, 1, completion);
            return;
        }

        using Android.Graphics.Path finalPath = CreatePath(active.Point, point);
        GestureDescription.StrokeDescription final = active.Stroke.ContinueStroke(
            finalPath, 0, 8, false)
            ?? throw new InvalidOperationException("Android no cerró el gesto de NOVORA.");
        active.Stroke.Dispose();
        DispatchStroke(final, completion, disposeAfterDispatch: true);
    }

    private void ExecuteScroll(NLControlInputCommand command, TaskCompletionSource completion)
    {
        PointF start = Scale(command);
        if (!float.IsFinite(command.HorizontalScroll) || !float.IsFinite(command.VerticalScroll))
            throw new InvalidDataException("Desplazamiento de touchpad inválido.");
        var metrics = Resources?.DisplayMetrics ?? throw new InvalidOperationException("Pantalla no disponible.");
        float distance = Math.Max(120, metrics.HeightPixels / 4f);
        PointF end = new(
            Math.Clamp(start.X + Math.Clamp(command.HorizontalScroll, -4, 4) * distance, 0, metrics.WidthPixels - 1),
            Math.Clamp(start.Y + Math.Clamp(command.VerticalScroll, -4, 4) * distance, 0, metrics.HeightPixels - 1));
        if (start == end) { completion.SetResult(); return; }
        DispatchPath(start, end, 80, completion);
    }

    private void DispatchPath(PointF start, PointF end, long durationMs, TaskCompletionSource completion)
    {
        using Android.Graphics.Path path = CreatePath(start, end);
        using var stroke = new GestureDescription.StrokeDescription(path, 0, durationMs);
        DispatchStroke(stroke, completion);
    }

    private static GestureDescription.StrokeDescription CreateStroke(
        PointF start, PointF end, long durationMs, bool willContinue)
    {
        using Android.Graphics.Path path = CreatePath(start, end);
        return new GestureDescription.StrokeDescription(path, 0, durationMs, willContinue);
    }

    private static Android.Graphics.Path CreatePath(PointF start, PointF end)
    {
        var path = new Android.Graphics.Path();
        path.MoveTo(start.X, start.Y);
        if (start != end)
            path.LineTo(end.X, end.Y);
        return path;
    }

    private void DispatchStroke(
        GestureDescription.StrokeDescription stroke,
        TaskCompletionSource completion,
        bool disposeAfterDispatch = false)
    {
        using var builder = new GestureDescription.Builder();
        builder.AddStroke(stroke);
        using GestureDescription gesture = builder.Build()
            ?? throw new InvalidOperationException("Android no creó el gesto de NOVORA.");
        if (!DispatchGesture(gesture,
                new GestureCallback(completion, disposeAfterDispatch ? stroke : null),
                MainHandler))
        {
            if (disposeAfterDispatch)
                stroke.Dispose();
            throw new InvalidOperationException("Android rechazó el gesto de NOVORA.");
        }
    }

    private PointF Scale(NLControlInputCommand command)
    {
        var metrics = Resources?.DisplayMetrics ?? throw new InvalidOperationException("Pantalla no disponible.");
        if (command.ScreenWidth == 0 || command.ScreenHeight == 0)
            throw new InvalidDataException("La orden no incluye el tamaño de la pantalla.");
        (float x, float y) = NLControlPointerGeometry.MapToCurrentOrientation(
            command.X, command.Y, command.ScreenWidth, command.ScreenHeight,
            metrics.WidthPixels, metrics.HeightPixels);
        return new PointF(
            Math.Clamp(x, 0, metrics.WidthPixels - 1),
            Math.Clamp(y, 0, metrics.HeightPixels - 1));
    }

    private void SetFocusedText(string text) => EditFocusedText(text);

    private void PasteOrSetFocusedText(string text)
    {
        using AccessibilityNodeInfo? root = RootInActiveWindow;
        if (root is null) return;

        using AccessibilityNodeInfo? inputFocus = root.FindFocus(NodeFocus.Input);
        if (TryEditNode(inputFocus, text) || (inputFocus?.PerformAction(Android.Views.Accessibility.Action.Paste) == true))
            return;

        using AccessibilityNodeInfo? accessibilityFocus = root.FindFocus(NodeFocus.Accessibility);
        if (TryEditNode(accessibilityFocus, text) || (accessibilityFocus?.PerformAction(Android.Views.Accessibility.Action.Paste) == true))
            return;

        if (TryEditFocusedDescendant(root, text) || TryPasteFocusedDescendant(root))
            return;
    }

    private static bool TryPasteFocusedDescendant(AccessibilityNodeInfo root)
    {
        var pending = new Queue<AccessibilityNodeInfo>();
        for (int index = 0; index < root.ChildCount; index++)
        {
            AccessibilityNodeInfo? child = root.GetChild(index);
            if (child is not null) pending.Enqueue(child);
        }
        while (pending.Count > 0)
        {
            using AccessibilityNodeInfo node = pending.Dequeue();
            if ((node.Focused || node.AccessibilityFocused) &&
                node.PerformAction(Android.Views.Accessibility.Action.Paste))
            {
                while (pending.TryDequeue(out AccessibilityNodeInfo? remaining)) remaining.Dispose();
                return true;
            }
            for (int index = 0; index < node.ChildCount; index++)
            {
                AccessibilityNodeInfo? child = node.GetChild(index);
                if (child is not null) pending.Enqueue(child);
            }
        }
        return false;
    }

    private void EditFocusedText(string input)
    {
        using AccessibilityNodeInfo? root = RootInActiveWindow;
        if (root is null)
            throw new InvalidOperationException("No hay una ventana Android activa.");

        using AccessibilityNodeInfo? inputFocus = root.FindFocus(NodeFocus.Input);
        if (TryEditNode(inputFocus, input))
            return;

        using AccessibilityNodeInfo? accessibilityFocus =
            root.FindFocus(NodeFocus.Accessibility);
        if (TryEditNode(accessibilityFocus, input))
            return;

        if (TryEditFocusedDescendant(root, input))
            return;

        throw new InvalidOperationException(
            "La aplicación activa no expuso un campo editable enfocado a Accesibilidad.");
    }

    private static bool TryEditFocusedDescendant(
        AccessibilityNodeInfo root,
        string input)
    {
        var pending = new Queue<AccessibilityNodeInfo>();
        for (int index = 0; index < root.ChildCount; index++)
        {
            AccessibilityNodeInfo? child = root.GetChild(index);
            if (child is not null)
                pending.Enqueue(child);
        }

        while (pending.Count > 0)
        {
            using AccessibilityNodeInfo node = pending.Dequeue();
            if ((node.Focused || node.AccessibilityFocused) &&
                TryEditNode(node, input))
            {
                while (pending.TryDequeue(out AccessibilityNodeInfo? remaining))
                    remaining.Dispose();
                return true;
            }

            for (int index = 0; index < node.ChildCount; index++)
            {
                AccessibilityNodeInfo? child = node.GetChild(index);
                if (child is not null)
                    pending.Enqueue(child);
            }
        }

        return false;
    }

    private static bool TryEditNode(
        AccessibilityNodeInfo? node,
        string input)
    {
        if (node is null ||
            (!node.Editable &&
             node.ActionList?.Any(action =>
                 action is not null &&
                 action.Id == AccessibilityNodeInfo.AccessibilityAction.ActionSetText?.Id) != true))
        {
            return false;
        }

        string current = NLControlAndroidInput.GetEditableText(
            node.Text?.ToString(),
            node.HintText?.ToString(),
            node.ShowingHintText);
        (string text, int caret) = NLAndroidKeyboardEditing.Insert(
            current, node.TextSelectionStart, node.TextSelectionEnd, input);

        using var args = new Bundle();
        args.PutCharSequence(
            AccessibilityNodeInfo.ActionArgumentSetTextCharsequence,
            new Java.Lang.String(text));
        if (!node.PerformAction(Android.Views.Accessibility.Action.SetText, args)) return false;
        // ACTION_SET_TEXT moves the cursor to the end. Restore insertion position for subsequent input.
        if (!SetNodeSelection(node, caret, caret))
            throw new InvalidOperationException("Android aceptó el texto pero no restauró la posición del cursor.");
        return true;
    }

    private void SetClipboard(string text)
    {
        var clipboard = (ClipboardManager)GetSystemService(ClipboardService)!;
        clipboard.PrimaryClip = ClipData.NewPlainText("NOVORA", text);
    }

    private bool TryCopyFocusedSelection(out string? selectedText)
    {
        selectedText = null;
        using AccessibilityNodeInfo? root = RootInActiveWindow;
        if (root is null) return false;

        using AccessibilityNodeInfo? node = root.FindFocus(NodeFocus.Input) ?? root.FindFocus(NodeFocus.Accessibility);
        if (node is not null)
        {
            selectedText = ExtractNodeSelectedText(node);
            if (node.PerformAction(Android.Views.Accessibility.Action.Copy)) return true;
        }

        var pending = new Queue<AccessibilityNodeInfo>();
        for (int i = 0; i < root.ChildCount; i++)
            if (root.GetChild(i) is { } child) pending.Enqueue(child);
        while (pending.Count > 0)
        {
            using AccessibilityNodeInfo current = pending.Dequeue();
            if (current.Focused || current.AccessibilityFocused ||
                (current.TextSelectionStart >= 0 && current.TextSelectionEnd > current.TextSelectionStart))
            {
                selectedText ??= ExtractNodeSelectedText(current);
                if (current.PerformAction(Android.Views.Accessibility.Action.Copy))
                {
                    while (pending.TryDequeue(out AccessibilityNodeInfo? rem)) rem.Dispose();
                    return true;
                }
            }
            for (int i = 0; i < current.ChildCount; i++)
                if (current.GetChild(i) is { } child) pending.Enqueue(child);
        }
        return false;
    }

    private static string? ExtractNodeSelectedText(AccessibilityNodeInfo node)
    {
        string text = NLControlAndroidInput.GetEditableText(
            node.Text?.ToString(), node.HintText?.ToString(), node.ShowingHintText);
        if (string.IsNullOrEmpty(text)) return null;
        int start = node.TextSelectionStart;
        int end = node.TextSelectionEnd;
        if (start >= 0 && end >= 0 && start != end)
        {
            int min = Math.Clamp(Math.Min(start, end), 0, text.Length);
            int max = Math.Clamp(Math.Max(start, end), 0, text.Length);
            if (max > min) return text[min..max];
        }
        return null;
    }

    private long? GetClipboardTimestamp()
    {
        var clipboard = (ClipboardManager)GetSystemService(ClipboardService)!;
        ClipDescription? description = clipboard.PrimaryClipDescription;
        return description is not null ? description.Timestamp : null;
    }

    private NLControlInputResponse ReadClipboardResponse(
        string? fallbackSelection, long? beforeTimestamp, bool copyAttempted)
    {
        var clipboard = (ClipboardManager)GetSystemService(ClipboardService)!;
        long? afterTimestamp = clipboard.PrimaryClipDescription?.Timestamp;
        string text = clipboard.PrimaryClip?.GetItemAt(0)?.CoerceToText(this)?.ToString() ?? string.Empty;
        bool clipUnchanged = copyAttempted && beforeTimestamp.HasValue && afterTimestamp == beforeTimestamp;
        if ((string.IsNullOrEmpty(text) || clipUnchanged) && !string.IsNullOrEmpty(fallbackSelection))
        {
            SetClipboard(fallbackSelection);
            text = fallbackSelection;
        }
        return new NLControlInputResponse(NLControlInputResponse.ClipboardType, Text: text);
    }

    private void StartApp(string? packageName)
    {
        if (string.IsNullOrWhiteSpace(packageName)) throw new InvalidDataException("Paquete Android vacío.");
        Intent intent = PackageManager?.GetLaunchIntentForPackage(packageName)
            ?? throw new InvalidOperationException("La aplicación no está instalada.");
        StartActivity(intent.AddFlags(ActivityFlags.NewTask));
    }

    private void RequireGlobalAction(GlobalAction action, string label)
    {
        if (!PerformGlobalAction(action))
            throw new InvalidOperationException($"Android rechazó la acción {label}.");
    }

    private sealed record PointerGesture(
        PointF Point,
        GestureDescription.StrokeDescription Stroke);

    private sealed class GestureCallback(
        TaskCompletionSource completion,
        GestureDescription.StrokeDescription? dispose) : GestureResultCallback
    {
        public override void OnCompleted(GestureDescription? gestureDescription)
        {
            dispose?.Dispose();
            completion.TrySetResult();
        }

        public override void OnCancelled(GestureDescription? gestureDescription) =>
            CompleteCancelled();

        private void CompleteCancelled()
        {
            dispose?.Dispose();
            completion.TrySetException(new InvalidOperationException("Android canceló el gesto."));
        }
    }
}

using System.Runtime.InteropServices;
using static Widget.App.Desktop.Native;

namespace Widget.App.Desktop;

/// Прозрачное окно с фигурой: место под окнами, Win+D, клики мимо фигуры.
/// Двигается только двойным нажатием с удержанием, чтобы не сдвинуть случайно.
/// Оба окна принадлежат рабочему столу, поэтому Win+D их не прячет.
sealed class WidgetWindow : IDisposable
{
    const uint Keep = SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZ;
    readonly WndProc _proc;               // держим ссылку, иначе сборщик мусора уберёт обработчик
    readonly nint _instance = GetModuleHandleW(null);
    nint _owner;
    bool _dragging, _moved, _item, _second;
    Point _grab, _down;
    long _downAt;

    /// Картинка: клики всегда проходят сквозь неё.
    public nint Handle { get; private set; }
    /// Невидимое окно по форме фигуры, ловит нажатия.
    public nint Touch { get; private set; }
    public Rect Bounds { get; private set; }
    public bool Alive => IsWindow(Handle) && IsWindow(Touch) && IsWindow(_owner);

    /// Точка окна в пикселях.
    public Action<int, int>? Clicked;
    /// Можно ли тащить то, что под мышью, отдельно от виджета. Dropped без точки – перенос сорвался.
    public Func<int, int, bool>? Take;
    public Action<int, int>? Dragged;
    public Action<(int X, int Y)?>? Dropped;
    public Action? Moved, DisplayChanged, HotKey, Escape, Menu;
    public Action<int>? Wheel;
    public bool Raised { get; private set; }
    /// Спящую фигуру двигают простым протягиванием: нажатие её только будит, сбить нечего.
    public bool Loose { get; set; }

    public WidgetWindow(Rect r, nint owner)
    {
        Bounds = r;
        _proc = Proc;
        var cls = new WndClass
        {
            Size = (uint)Marshal.SizeOf<WndClass>(), Proc = Marshal.GetFunctionPointerForDelegate(_proc),
            Instance = _instance, Cursor = LoadCursorW(0, 32512), Name = "DnaWidget",
        };
        RegisterClassExW(ref cls);
        Create(owner);
    }

    /// Создаёт окна заново. Нужно и после перезапуска проводника: без хозяина Win+D прячет виджет.
    public void Create(nint owner)
    {
        Destroy();
        _dragging = false;
        _owner = owner;
        Handle = Make("Виджет ДНК", ExNoRedirection | ExTransparent, 255, owner);
        Touch = Make("Виджет ДНК: нажатия", 0, 1, owner);
        foreach (var h in Windows) ShowWindow(h, 4);
        Lower();
    }

    nint Make(string name, uint ex, byte alpha, nint owner)
    {
        var b = Bounds;
        var h = CreateWindowExW(ex | ExLayered | ExNoActivate | ExToolWindow, "DnaWidget", name, WsPopup, b.Left, b.Top, b.Width, b.Height, 0, 0, _instance, 0);
        if (h == 0) throw new InvalidOperationException("Окно не создано: " + Marshal.GetLastWin32Error());
        SetLayeredWindowAttributes(h, 0, alpha, 2);
        SetWindowLongPtrW(h, GwlOwner, owner);
        return h;
    }

    // Сначала нажатия, потом картинка: при опускании вниз картинка окажется под ними.
    nint[] Windows => [Touch, Handle];

    public void SetTouchRegion(nint region) => SetWindowRgn(Touch, region, false);

    public void Place(Rect r)
    {
        Bounds = r;
        foreach (var h in Windows) SetWindowPos(h, 0, r.Left, r.Top, r.Width, r.Height, SwpNoActivate | SwpNoOwnerZ | 4);
    }

    /// Наверх по сочетанию клавиш.
    public void Raise() { Raised = true; foreach (var h in Windows) SetWindowPos(h, Topmost, 0, 0, 0, 0, Keep); }

    public void Lower()
    {
        Raised = false;
        foreach (var h in Windows) SetWindowPos(h, NoTopmost, 0, 0, 0, 0, Keep);
        foreach (var h in Windows) SetWindowPos(h, Bottom, 0, 0, 0, 0, Keep);
    }

    /// Берёт клавиатуру, чтобы работал Esc.
    public void Focus() => SetForegroundWindow(Touch);

    /// Курсор в пикселях окна или null, если он не над фигурой.
    public (int X, int Y)? Cursor()
    {
        GetCursorPos(out var p);
        return WindowFromPoint(p) == Touch ? (p.X - Bounds.Left, p.Y - Bounds.Top) : null;
    }

    /// Ошибка в обработчике. Через границу с Windows её пускать нельзя: программа закрылась бы без следа.
    public Action<Exception>? Failed;
    nint Proc(nint h, uint m, nint w, nint l)
    {
        try { return Handler(h, m, w, l); }
        catch (Exception e) { _dragging = false; Failed?.Invoke(e); return 0; }
    }

    nint Handler(nint h, uint m, nint w, nint l)
    {
        switch (m)
        {
            case WmMouseActivate: return 3;       // нажатие не забирает ввод у другой программы
            case WmActivate when (w & 0xFFFF) != 0 && !Raised:
                // Ввод забрали, но из-под чужих окон не вылезаем.
                Lower();
                return 0;
            case WmKeyDown when w == 0x1B: Escape?.Invoke(); return 0;
            case WmMouseWheel: Wheel?.Invoke((short)(w >> 16)); return 0;
            case WmRUp: Focus(); Menu?.Invoke(); return 0;
            case WmHotKey: HotKey?.Invoke(); return 0;
            case WmDisplayChange or WmDpiChanged when h == Handle: DisplayChanged?.Invoke(); return 0;
            case WmLDown:
                GetCursorPos(out _grab);
                _second = Environment.TickCount64 - _downAt < GetDoubleClickTime() && Math.Abs(_grab.X - _down.X) + Math.Abs(_grab.Y - _down.Y) < 12;
                _down = _grab; _downAt = Environment.TickCount64; _dragging = true; _moved = false; SetCapture(h);
                _second |= Loose;
                _item = !_second && (Take?.Invoke(_grab.X - Bounds.Left, _grab.Y - Bounds.Top) ?? false);
                return 0;
            case WmMouseMove when _dragging:
                GetCursorPos(out var p);
                if (!_moved && Math.Abs(p.X - _grab.X) + Math.Abs(p.Y - _grab.Y) < 6) return 0;
                _moved = true;
                if (_item) { Dragged?.Invoke(p.X - Bounds.Left, p.Y - Bounds.Top); return 0; }
                if (!_second) return 0;
                var b = Bounds; int dx = p.X - _grab.X, dy = p.Y - _grab.Y; _grab = p;
                Place(new() { Left = b.Left + dx, Top = b.Top + dy, Right = b.Right + dx, Bottom = b.Bottom + dy });
                return 0;
            // Мышь отобрало другое окно: запись остаётся на месте.
            case WmCaptureChanged when _dragging && _item:
                _dragging = false; if (_moved) Dropped?.Invoke(null);
                return 0;
            case WmLUp when _dragging:
                _dragging = false; ReleaseCapture();
                if (_moved && _item) { GetCursorPos(out var at); Dropped?.Invoke((at.X - Bounds.Left, at.Y - Bounds.Top)); }
                else if (_moved && _second) Moved?.Invoke();
                else
                {
                    // Рука дрогнула – это всё равно нажатие. Повели далеко – передумали.
                    GetCursorPos(out var c); if (Math.Abs(c.X - _down.X) + Math.Abs(c.Y - _down.Y) > 24) return 0;
                    Focus(); Clicked?.Invoke(_down.X - Bounds.Left, _down.Y - Bounds.Top);
                }
                return 0;
        }
        return DefWindowProcW(h, m, w, l);
    }

    void Destroy() { foreach (var h in Windows) if (h != 0) DestroyWindow(h); }

    public void Dispose() => Destroy();
}

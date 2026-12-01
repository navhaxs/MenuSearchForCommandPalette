using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace MenuSearch.Core.Tests;

internal enum MenuKind
{
    Item,
    Separator,
    OwnerDraw,
}

internal sealed record MenuSpec(string? Text, uint Id = 0, bool Disabled = false, MenuSpec[]? Children = null, MenuKind Kind = MenuKind.Item)
{
    public static readonly MenuSpec Separator = new(null, Kind: MenuKind.Separator);

    public static MenuSpec OwnerDraw(uint id) => new(null, id, Kind: MenuKind.OwnerDraw);
}

/// <summary>A real top-level window with an HMENU menu bar, pumping messages on its own thread.</summary>
internal sealed class TestMenuWindow : IDisposable
{
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private readonly string _className = "MenuSearchTest_" + Guid.NewGuid().ToString("N");
    private readonly MenuSpec[] _spec;
    private readonly List<uint> _commands = [];
    private readonly List<IntPtr> _popups = [];
    private readonly List<IntPtr> _uninit = [];
    private readonly List<(uint Index, IntPtr Menu)> _menuCommands = [];
    private readonly bool _notifyByPosition;
    private readonly Dictionary<uint, HMENU> _owners = [];
    private readonly object _lock = new();
    private readonly WNDPROC _wndProc;
    private Exception? _startupError;

    private TestMenuWindow(MenuSpec[] spec, bool notifyByPosition)
    {
        _spec = spec;
        _notifyByPosition = notifyByPosition;
        _wndProc = WndProc;
        _thread = new Thread(Run) { IsBackground = true, Name = "TestMenuWindow" };
    }

    public IntPtr Hwnd { get; private set; }

    public IReadOnlyList<uint> CommandsReceived
    {
        get { lock (_lock) { return _commands.ToArray(); } }
    }

    public IReadOnlyList<IntPtr> InitMenuPopupReceived
    {
        get { lock (_lock) { return _popups.ToArray(); } }
    }

    public IReadOnlyList<IntPtr> UninitMenuPopupReceived
    {
        get { lock (_lock) { return _uninit.ToArray(); } }
    }

    /// <summary>Greys out the item with this command id (as an app might after the menu was scanned).</summary>
    public void DisableItem(uint id)
        => PInvoke.EnableMenuItem(_owners[id], id, MENU_ITEM_FLAGS.MF_BYCOMMAND | MENU_ITEM_FLAGS.MF_GRAYED);

    /// <summary>Changes the label of the item with this command id, keeping its id.</summary>
    public unsafe void RenameItem(uint id, string newText)
    {
        fixed (char* p = newText)
        {
            PInvoke.ModifyMenu(_owners[id], id, MENU_ITEM_FLAGS.MF_BYCOMMAND | MENU_ITEM_FLAGS.MF_STRING, id, p);
        }
    }

    /// <summary>WM_MENUCOMMAND messages received (item position, containing menu), as sent by MNS_NOTIFYBYPOS menus.</summary>
    public IReadOnlyList<(uint Index, IntPtr Menu)> MenuCommandMessagesReceived
    {
        get { lock (_lock) { return _menuCommands.ToArray(); } }
    }

    /// <summary>The popup (submenu) handle that directly contains the item with this command id.</summary>
    public unsafe IntPtr ContainingMenuOf(uint id) => (IntPtr)_owners[id].Value;

    public static TestMenuWindow Create(params MenuSpec[] top) => Start(top, notifyByPosition: false);

    /// <summary>Like <see cref="Create"/>, but every menu has MNS_NOTIFYBYPOS (as Studio One does).</summary>
    public static TestMenuWindow CreateNotifyByPosition(params MenuSpec[] top) => Start(top, notifyByPosition: true);

    private static TestMenuWindow Start(MenuSpec[] top, bool notifyByPosition)
    {
        var window = new TestMenuWindow(top, notifyByPosition);
        window._thread.Start();
        window._ready.Wait();
        if (window._startupError is not null)
        {
            throw new InvalidOperationException("Test window failed to start", window._startupError);
        }

        return window;
    }

    public bool WaitForCommand(uint id, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (CommandsReceived.Contains(id))
            {
                return true;
            }

            Thread.Sleep(10);
        }

        return CommandsReceived.Contains(id);
    }

    public void Dispose()
    {
        if (Hwnd != IntPtr.Zero && PInvoke.IsWindow(new HWND(Hwnd)))
        {
            PInvoke.PostMessage(new HWND(Hwnd), PInvoke.WM_CLOSE, default, default);
        }

        _thread.Join(TimeSpan.FromSeconds(2));
    }

    private unsafe void Run()
    {
        try
        {
            using var module = PInvoke.GetModuleHandle((string?)null);
            fixed (char* name = _className)
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<WNDCLASSEXW>(),
                    lpfnWndProc = _wndProc,
                    hInstance = (HINSTANCE)module.DangerousGetHandle(),
                    lpszClassName = name,
                };
                if (PInvoke.RegisterClassEx(wc) == 0)
                {
                    throw new InvalidOperationException("RegisterClassEx failed");
                }

                var hwnd = PInvoke.CreateWindowEx(
                    0, _className, "MenuSearch test window", WINDOW_STYLE.WS_OVERLAPPEDWINDOW,
                    0, 0, 300, 200, HWND.Null, null, null, null);
                if (hwnd == HWND.Null)
                {
                    throw new InvalidOperationException("CreateWindowEx failed");
                }

                if (_spec.Length > 0)
                {
                    var bar = Build(_spec, isBar: true);
                    if (_notifyByPosition)
                    {
                        var style = new MENUINFO
                        {
                            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MENUINFO>(),
                            fMask = MENUINFO_MASK.MIM_STYLE | MENUINFO_MASK.MIM_APPLYTOSUBMENUS,
                            dwStyle = MENUINFO_STYLE.MNS_NOTIFYBYPOS,
                        };
                        PInvoke.SetMenuInfo(bar, &style);
                    }

                    PInvoke.SetMenu(hwnd, bar);
                }

                Hwnd = hwnd;
            }
        }
        catch (Exception ex)
        {
            _startupError = ex;
            _ready.Set();
            return;
        }

        _ready.Set();
        while (PInvoke.GetMessage(out var msg, HWND.Null, 0, 0))
        {
            PInvoke.TranslateMessage(in msg);
            PInvoke.DispatchMessage(in msg);
        }

    }

    private unsafe HMENU Build(MenuSpec[] items, bool isBar)
    {
        var menu = isBar ? PInvoke.CreateMenu() : PInvoke.CreatePopupMenu();
        foreach (var item in items)
        {
            var disabled = item.Disabled ? MENU_ITEM_FLAGS.MF_GRAYED : 0;
            if (item.Kind == MenuKind.Separator)
            {
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, default(PCWSTR));
            }
            else if (item.Kind == MenuKind.OwnerDraw)
            {
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_OWNERDRAW, item.Id, default(PCWSTR));
            }
            else if (item.Children is not null)
            {
                var sub = Build(item.Children, isBar: false);
                AppendText(menu, MENU_ITEM_FLAGS.MF_POPUP | disabled, (nuint)sub.Value, item.Text!);
            }
            else
            {
                AppendText(menu, MENU_ITEM_FLAGS.MF_STRING | disabled, item.Id, item.Text!);
                _owners[item.Id] = menu;
            }
        }

        return menu;
    }

    private static unsafe void AppendText(HMENU menu, MENU_ITEM_FLAGS flags, nuint id, string text)
    {
        fixed (char* p = text)
        {
            if (!PInvoke.AppendMenu(menu, flags, id, p))
            {
                throw new InvalidOperationException($"AppendMenu failed for '{text}' (id {id}): {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}");
            }
        }
    }

    private LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        switch (msg)
        {
            case PInvoke.WM_COMMAND:
                lock (_lock) { _commands.Add((uint)(wParam.Value & 0xFFFF)); }
                break;
            case PInvoke.WM_INITMENUPOPUP:
                lock (_lock) { _popups.Add((IntPtr)wParam.Value); }
                break;
            case PInvoke.WM_MENUCOMMAND:
                lock (_lock) { _menuCommands.Add(((uint)wParam.Value, (IntPtr)lParam.Value)); }
                break;
            case PInvoke.WM_UNINITMENUPOPUP:
                lock (_lock) { _uninit.Add((IntPtr)wParam.Value); }
                break;
            case PInvoke.WM_CLOSE:
                PInvoke.DestroyWindow(hwnd);
                return default;
            case PInvoke.WM_DESTROY:
                PInvoke.PostQuitMessage(0);
                return default;
        }

        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }
}

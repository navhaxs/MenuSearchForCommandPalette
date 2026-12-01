using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace MenuSearch.Core;

/// <summary>
/// Reads a window's classic Win32 menu bar (HMENU tree). Fast and silent: nothing is opened on screen.
/// Returns an empty list for windows without a menu bar.
/// </summary>
public sealed unsafe class Win32MenuProvider : IMenuProvider
{
    private const uint PopulateTimeoutMs = 200;

    private readonly bool _populateSubmenus;

    /// <param name="populateSubmenus">
    /// Send WM_INITMENUPOPUP before reading each submenu so apps that fill menus lazily do so.
    /// </param>
    public Win32MenuProvider(bool populateSubmenus = true)
    {
        _populateSubmenus = populateSubmenus;
    }

    public IReadOnlyList<MenuCommand> GetCommands(IntPtr hwnd, CancellationToken ct)
    {
        var window = new HWND(hwnd);
        var bar = PInvoke.GetMenu(window);
        if (bar.IsNull)
        {
            return [];
        }

        var results = new List<MenuCommand>();
        Walk(window, bar, [], results, ct);
        return results;
    }

    private void Walk(HWND window, HMENU menu, List<string> path, List<MenuCommand> results, CancellationToken ct)
    {
        var count = PInvoke.GetMenuItemCount(menu);
        for (uint index = 0; index < count; index++)
        {
            ct.ThrowIfCancellationRequested();

            var info = new MENUITEMINFOW
            {
                cbSize = (uint)sizeof(MENUITEMINFOW),
                fMask = MENU_ITEM_MASK.MIIM_FTYPE | MENU_ITEM_MASK.MIIM_STATE | MENU_ITEM_MASK.MIIM_ID | MENU_ITEM_MASK.MIIM_SUBMENU,
            };
            if (!PInvoke.GetMenuItemInfo(menu, index, true, &info))
            {
                continue;
            }

            const MENU_ITEM_TYPE NoText = MENU_ITEM_TYPE.MFT_SEPARATOR | MENU_ITEM_TYPE.MFT_OWNERDRAW | MENU_ITEM_TYPE.MFT_BITMAP;
            const MENU_ITEM_STATE Disabled = MENU_ITEM_STATE.MFS_DISABLED | MENU_ITEM_STATE.MFS_GRAYED;
            if ((info.fType & NoText) != 0 || (info.fState & Disabled) != 0)
            {
                continue;
            }

            var raw = ReadText(menu, index);
            if (string.IsNullOrEmpty(raw))
            {
                continue;
            }

            var label = MenuText.Clean(raw, out var shortcut);
            if (label.Length == 0)
            {
                continue;
            }

            if (!info.hSubMenu.IsNull)
            {
                if (_populateSubmenus)
                {
                    nuint ignored;
                    PInvoke.SendMessageTimeout(
                        window,
                        PInvoke.WM_INITMENUPOPUP,
                        (nuint)info.hSubMenu.Value,
                        (nint)index,
                        SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_ABORTIFHUNG,
                        PopulateTimeoutMs,
                        &ignored);
                }

                path.Add(label);
                Walk(window, info.hSubMenu, path, results, ct);
                path.RemoveAt(path.Count - 1);
                continue;
            }

            var id = info.wID;
            results.Add(new MenuCommand(
                [.. path, label],
                shortcut,
                () => PInvoke.IsWindow(window) && PInvoke.PostMessage(window, PInvoke.WM_COMMAND, (nuint)(id & 0xFFFF), 0)));
        }
    }

    private static string? ReadText(HMENU menu, uint index)
    {
        var info = new MENUITEMINFOW
        {
            cbSize = (uint)sizeof(MENUITEMINFOW),
            fMask = MENU_ITEM_MASK.MIIM_STRING,
        };
        if (!PInvoke.GetMenuItemInfo(menu, index, true, &info) || info.cch == 0)
        {
            return null;
        }

        var buffer = new char[info.cch + 1];
        fixed (char* p = buffer)
        {
            info.dwTypeData = p;
            info.cch = (uint)buffer.Length;
            if (!PInvoke.GetMenuItemInfo(menu, index, true, &info))
            {
                return null;
            }

            return new string(p, 0, (int)info.cch);
        }
    }
}

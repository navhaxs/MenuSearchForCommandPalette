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

    /// <param name="Menu">Handle of the menu directly containing the item.</param>
    /// <param name="Index">Zero-based position of the item in <paramref name="Menu"/>.</param>
    /// <param name="NotifyByPosition">
    /// The menu has MNS_NOTIFYBYPOS: choosing an item sends WM_MENUCOMMAND (position + menu), not WM_COMMAND (id).
    /// Ids in such menus are not reliable (some apps restart them at 1 in every submenu).
    /// </param>
    private readonly record struct Entry(string[] Path, uint Id, string? Shortcut, nint Menu, uint Index, bool NotifyByPosition);

    public IReadOnlyList<MenuCommand> GetCommands(IntPtr hwnd, CancellationToken ct)
    {
        var window = new HWND(hwnd);
        return Read(window, ct)
            .Select(entry => new MenuCommand(entry.Path, entry.Shortcut, () => RunIfUnchanged(window, entry)))
            .ToArray();
    }

    private List<Entry> Read(HWND window, CancellationToken ct)
    {
        var results = new List<Entry>();
        var bar = PInvoke.GetMenu(window);
        if (!bar.IsNull)
        {
            Walk(window, bar, [], results, ct);
        }

        return results;
    }

    /// <summary>Runs the command only if the same item (same path and id) is still present and enabled.</summary>
    private bool RunIfUnchanged(HWND window, Entry scanned)
    {
        if (!PInvoke.IsWindow(window))
        {
            return false;
        }

        // Use the freshly read entry: menu handles and positions are only valid for the menu as it is now.
        var entries = Read(window, CancellationToken.None);
        var found = entries.FindIndex(current =>
            current.Path.AsSpan().SequenceEqual(scanned.Path)
            && (current.NotifyByPosition ? current.Index == scanned.Index : current.Id == scanned.Id));
        if (found < 0)
        {
            return false;
        }

        var target = entries[found];
        return target.NotifyByPosition
            ? PInvoke.PostMessage(window, PInvoke.WM_MENUCOMMAND, target.Index, target.Menu)
            : PInvoke.PostMessage(window, PInvoke.WM_COMMAND, (nuint)(target.Id & 0xFFFF), 0);
    }

    private static bool NotifiesByPosition(HMENU menu)
    {
        var info = new MENUINFO { cbSize = (uint)sizeof(MENUINFO), fMask = MENUINFO_MASK.MIM_STYLE };
        return PInvoke.GetMenuInfo(menu, &info) && (info.dwStyle & MENUINFO_STYLE.MNS_NOTIFYBYPOS) != 0;
    }

    private void Walk(HWND window, HMENU menu, List<string> path, List<Entry> results, CancellationToken ct)
    {
        var count = PInvoke.GetMenuItemCount(menu);
        var byPosition = NotifiesByPosition(menu);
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
                if (_populateSubmenus)
                {
                    // Pair every WM_INITMENUPOPUP with WM_UNINITMENUPOPUP so apps that fill menus on init can clean up.
                    nuint ignoredUninit;
                    PInvoke.SendMessageTimeout(
                        window,
                        PInvoke.WM_UNINITMENUPOPUP,
                        (nuint)info.hSubMenu.Value,
                        0,
                        SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_ABORTIFHUNG,
                        PopulateTimeoutMs,
                        &ignoredUninit);
                }

                continue;
            }

            results.Add(new Entry([.. path, label], info.wID, shortcut, (nint)menu.Value, index, byPosition));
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

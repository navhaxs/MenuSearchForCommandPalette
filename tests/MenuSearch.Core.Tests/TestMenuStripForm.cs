using System.Collections.Concurrent;
using System.Drawing;
using System.Windows.Forms;

namespace MenuSearch.Core.Tests;

internal sealed record StripSpec(string Text, bool Enabled = true, StripSpec[]? Children = null);

/// <summary>A WinForms window with a MenuStrip (no Win32 HMENU), on its own STA UI thread.</summary>
internal sealed class TestMenuStripForm : IDisposable
{
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _shown = new();
    private readonly ConcurrentQueue<string> _clicked = new();
    private Form? _form;

    private TestMenuStripForm(StripSpec[] spec)
    {
        _thread = new Thread(() => Run(spec)) { IsBackground = true, Name = "TestMenuStripForm" };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    public IntPtr Hwnd { get; private set; }

    public IReadOnlyCollection<string> Clicked => _clicked.ToArray();

    public static TestMenuStripForm Create(params StripSpec[] top)
    {
        var form = new TestMenuStripForm(top);
        form._thread.Start();
        if (!form._shown.Wait(TimeSpan.FromSeconds(10)))
        {
            throw new TimeoutException("Test form did not show");
        }

        return form;
    }

    public bool WaitForClick(string text, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline && !_clicked.Contains(text))
        {
            Thread.Sleep(10);
        }

        return _clicked.Contains(text);
    }

    /// <summary>Removes a child item from a top-level menu (as an app might after the menu was scanned).</summary>
    public void RemoveItem(string topText, string childText)
        => _form!.Invoke(() =>
        {
            var top = _form.MainMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == topText);
            top.DropDownItems.Remove(top.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == childText));
        });

    public bool IsDropDownOpen(string topText)
        => (bool)_form!.Invoke(() => _form.MainMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == topText).DropDown.Visible);

    /// <summary>Waits (up to the timeout) for the top-level menu's dropdown to close; a UIA collapse lands asynchronously.</summary>
    public bool WaitForDropDownClosed(string topText, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline && IsDropDownOpen(topText))
        {
            Thread.Sleep(20);
        }

        return !IsDropDownOpen(topText);
    }

    public void Dispose()
    {
        if (_form is { IsDisposed: false } form)
        {
            try
            {
                form.Invoke(form.Close);
            }
            catch (InvalidOperationException)
            {
                // form already gone
            }
        }

        _thread.Join(TimeSpan.FromSeconds(2));
    }

    private void Run(StripSpec[] spec)
    {
        using var form = new Form
        {
            Text = "MenuSearch UIA test form",
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-3000, -3000),
            Size = new Size(300, 200),
            ShowInTaskbar = false,
        };
        if (spec.Length > 0)
        {
            var strip = new MenuStrip();
            foreach (var item in spec)
            {
                strip.Items.Add(Build(item));
            }

            form.MainMenuStrip = strip;
            form.Controls.Add(strip);
        }

        form.Shown += (_, _) =>
        {
            _form = form;
            Hwnd = form.Handle;
            _shown.Set();
        };
        Application.Run(form);
    }

    private ToolStripMenuItem Build(StripSpec spec)
    {
        var item = new ToolStripMenuItem(spec.Text) { Enabled = spec.Enabled };
        if (spec.Children is not null)
        {
            foreach (var child in spec.Children)
            {
                item.DropDownItems.Add(Build(child));
            }
        }
        else
        {
            item.Click += (_, _) => _clicked.Enqueue(spec.Text);
        }

        return item;
    }
}

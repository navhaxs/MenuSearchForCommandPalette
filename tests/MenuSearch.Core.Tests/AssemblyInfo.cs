using Xunit;

// The tests drive real windows (Win32 menus, WinForms + UI Automation) on one shared desktop. Run them one at a time:
// in parallel they contend for focus and UIA and fail intermittently.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

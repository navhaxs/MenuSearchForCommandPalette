using Xunit;

namespace MenuSearch.Core.Tests;

public class AppNameTests
{
    [Fact]
    public void Choose_prefers_the_file_description_trimmed()
        => Assert.Equal("Studio One", AppName.Choose("  Studio One ", "PreSonus Studio One Pro", @"C:\Apps\Studio One.exe"));

    [Fact]
    public void Choose_falls_back_to_product_name_when_description_is_blank()
        => Assert.Equal("Product Name", AppName.Choose("   ", "Product Name", @"C:\Apps\app.exe"));

    [Fact]
    public void Choose_falls_back_to_the_file_name_without_extension()
    {
        Assert.Equal("regedit", AppName.Choose(null, null, @"C:\Windows\regedit.exe"));
        Assert.Equal("regedit", AppName.Choose("", "", @"C:\Windows\regedit.exe"));
    }

    [Fact]
    public void FromExecutable_uses_the_file_name_when_the_file_has_no_version_info()
        => Assert.Equal("NoSuchApp", AppName.FromExecutable(@"C:\definitely\not\here\NoSuchApp.exe"));

    [Fact]
    public void FromExecutable_reads_the_description_of_a_real_executable()
    {
        var name = AppName.FromExecutable(Path.Combine(Environment.SystemDirectory, "cmd.exe"));

        Assert.False(string.IsNullOrWhiteSpace(name));
        Assert.NotEqual("cmd", name); // cmd.exe carries a real description ("Windows Command Processor")
    }
}

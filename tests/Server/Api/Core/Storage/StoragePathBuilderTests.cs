using System;
using DevInstance.DevCoreApp.Server.StorageProcessor.Core;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Storage;

public class StoragePathBuilderTests
{
    [Theory]
    [InlineData("report.csv", "report.csv")]
    [InlineData("My Photo (1).JPG", "My_Photo__1_.JPG")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("..\\..\\win.ini", "win.ini")]
    [InlineData("..", "file")]
    [InlineData(".hidden", "hidden")]
    [InlineData("", "file")]
    [InlineData("счёт.pdf", "____.pdf")]
    public void SanitizeFileName_KeepsOnlySafeCharacters(string input, string expected)
    {
        Assert.Equal(expected, StoragePathBuilder.SanitizeFileName(input));
    }

    [Fact]
    public void SanitizeFileName_CutsLongNamesButKeepsTheExtension()
    {
        var name = new string('a', 300) + ".xlsx";

        var safe = StoragePathBuilder.SanitizeFileName(name);

        Assert.Equal(StoragePathBuilder.MaxFileNameLength, safe.Length);
        Assert.EndsWith(".xlsx", safe);
    }

    [Fact]
    public void NewPath_IsDatePartitionedWithForwardSlashes()
    {
        var path = StoragePathBuilder.NewPath("a.txt", new DateTime(2026, 3, 7, 0, 0, 0, DateTimeKind.Utc));

        Assert.Matches(@"^2026/03/07/[0-9a-f]{32}_a\.txt$", path);
    }
}

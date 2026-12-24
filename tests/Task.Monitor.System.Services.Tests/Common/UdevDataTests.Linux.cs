#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Tests.Common;

public sealed class UdevDataTests
{
    private static readonly string[] Record = [
        "S:disk/by-id/nvme-APPLE_SSD_AP0512N_C02",
        "I:8166528",
        "E:ID_MODEL=Samsung_SSD_860_EVO_500GB",
        @"E:ID_MODEL_ENC=Samsung\x20SSD\x20860\x20EVO\x20500GB\x20\x20\x20",
        "E:ID_SERIAL_SHORT=S3Z1NB0K",
        "E:ID_FS_LABEL=",
        "G:systemd"
    ];

    [Fact]
    public void An_Empty_Value_Is_Not_Text() =>
        Assert.Null(UdevData.GetText(UdevData.Parse(Record), "ID_FS_LABEL"));

    [Fact]
    public void A_Missing_Record_Has_No_Properties() =>
        Assert.Empty(UdevData.Read($"b999:{Random.Shared.Next()}"));

    [Fact]
    public void Only_Property_Lines_Are_Read() =>
        Assert.Equal(["ID_FS_LABEL", "ID_MODEL", "ID_MODEL_ENC", "ID_SERIAL_SHORT"], UdevData.Parse(Record).Keys.Order());

    [Fact]
    public void The_Encoded_Value_Is_Preferred_And_Trimmed() =>
        Assert.Equal("Samsung SSD 860 EVO 500GB", UdevData.GetText(UdevData.Parse(Record), "ID_MODEL"));

    [Fact]
    public void The_Plain_Value_Is_Used_Without_An_Encoded_One() =>
        Assert.Equal("S3Z1NB0K", UdevData.GetText(UdevData.Parse(Record), "ID_SERIAL_SHORT"));

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData(@"a\x20b", "a b")]
    [InlineData(@"caf\xc3\xa9", "café")]
    [InlineData(@"bad\xzz", @"bad\xzz")]
    [InlineData(@"cut\x2", @"cut\x2")]
    public void Unescape_Decodes_Hex_Bytes_As_Utf8(string value, string expected) =>
        Assert.Equal(expected, UdevData.Unescape(value));
}
#endif

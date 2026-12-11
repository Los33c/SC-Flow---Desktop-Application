using System.Security.Cryptography;
using System.Text;
using SCFlow.Protocol.Update;

namespace SCFlow.Protocol.Tests;

public class LocalFirmwareTests
{
    private const string Cat = FirmwareCatalogTests.Cat, Svc = FirmwareCatalogTests.Svc;

    private static byte[] File(int seed = 5)
    {
        var data = new byte[5000];
        new Random(seed).NextBytes(data);
        return data;
    }

    private static byte[] Catalog(byte[] file) => FirmwareCatalogTests.InfoFile(FirmwareCatalogTests.InfoXml(
        "https://dl.example/fw/WH_TEST_200.bin", Convert.ToHexString(SHA1.HashData(file)).ToLowerInvariant(), file.Length));

    [Fact]
    public void A_file_the_catalog_lists_is_identified_with_its_version_and_model_rule()
    {
        var file = File();
        var check = LocalFirmware.Check(Catalog(file), "test", LocalFirmware.Hash(file), (Cat, Svc));
        Assert.True(check.IdsProven);
        Assert.Equal((Cat, Svc), (check.CategoryId, check.ServiceId));
        Assert.NotNull(check.Entry);
        Assert.Equal("2.0.0", check.Entry!.Version);
        Assert.Equal("WH_TEST_200.bin", check.Entry.FileName);
        Assert.True(check.Entry.AcceptsModel("WH-TEST"));
        Assert.False(check.Entry.AcceptsModel("WH-OTHER"));
        Assert.Contains("Model Equal WH-TEST", check.Entry.Rules);
        Assert.Equal(["2.0.0"], check.Versions);
    }

    [Fact]
    public void A_different_file_is_not_identified_even_with_the_same_size()
    {
        var check = LocalFirmware.Check(Catalog(File(5)), "test", LocalFirmware.Hash(File(6)), (Cat, Svc));
        Assert.Null(check.Entry);
        Assert.Equal(["2.0.0"], check.Versions);
    }

    [Fact]
    public void A_catalog_for_another_service_id_does_not_verify_for_this_one()
    {
        var file = File();
        var ex = Assert.Throws<InvalidDataException>(() => LocalFirmware.Check(Catalog(file), "test", LocalFirmware.Hash(file), (Cat, "HP0099")));
        Assert.Contains("integrity", ex.Message);
        var check = LocalFirmware.Check(Catalog(file), "test", LocalFirmware.Hash(file), (Cat, "HP0099"), (Cat, Svc));
        Assert.Equal(Svc, check.ServiceId);
        Assert.NotNull(check.Entry);
    }

    [Fact]
    public void A_catalog_without_a_digest_proves_nothing()
    {
        var file = File();
        string xml = FirmwareCatalogTests.InfoXml("https://dl.example/fw/a.bin", Convert.ToHexString(SHA1.HashData(file)).ToLowerInvariant(), file.Length);
        byte[] catalog = [.. Encoding.UTF8.GetBytes("eaid:ENC0001\ndaid:HAS0001\n\n"), .. Encoding.UTF8.GetBytes(xml)];
        var check = LocalFirmware.Check(catalog, "test", LocalFirmware.Hash(file), ("ANY", "IDS"));
        Assert.False(check.IdsProven);
        Assert.Null(check.Entry);
    }

    [Fact]
    public void Ids_and_the_catalog_are_found_from_sonys_folder_layout()
    {
        string root = Path.Combine(Path.GetTempPath(), "scflow-fw-" + Guid.NewGuid().ToString("N"));
        try
        {
            string dir = Path.Combine(root, Cat, Svc, "contents", "0002");
            Directory.CreateDirectory(dir);
            Directory.CreateDirectory(Path.Combine(root, Cat, Svc, "info"));
            string path = Path.Combine(dir, "fw.bin");
            System.IO.File.WriteAllBytes(path, [1, 2, 3]);
            Assert.Null(LocalFirmware.CatalogNear(path));
            string info = Path.Combine(root, Cat, Svc, "info", "info.xml");
            System.IO.File.WriteAllBytes(info, [0]);
            Assert.Equal((Cat, Svc), LocalFirmware.IdsFromPath(path));
            Assert.Equal(info, LocalFirmware.CatalogNear(path));
            Assert.Null(LocalFirmware.IdsFromPath(Path.Combine(root, "fw.bin")));
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("1.0.9", "1.1.2", -1)]
    [InlineData("1.1.2", "1.1.2", 0)]
    [InlineData("2.0.0", "1.1.2", 1)]
    public void Versions_are_compared_as_sony_compares_them(string file, string installed, int expected) =>
        Assert.Equal(expected, LocalFirmware.Compare(file, installed));

    [Fact]
    public void An_empty_version_cannot_be_compared() => Assert.Null(LocalFirmware.Compare("", "1.0.0"));
}

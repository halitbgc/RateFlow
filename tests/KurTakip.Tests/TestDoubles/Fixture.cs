namespace KurTakip.Tests.TestDoubles;

/// <summary>Test çıktısına kopyalanan Fixtures klasöründen dosya okur.</summary>
internal static class Fixture
{
    public static string Read(string relativePath) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", relativePath), System.Text.Encoding.UTF8);

    public static string DunyaKatilim(string fileName) => Read(Path.Combine("DunyaKatilim", fileName));
}

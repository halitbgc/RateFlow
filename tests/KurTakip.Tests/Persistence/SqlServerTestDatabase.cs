using KurTakip.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KurTakip.Tests.Persistence;

/// <summary>
/// Testlere özel, geçici bir SQL Server veritabanı. Migration'larla oluşturulur, test sınıfı bitince silinir.
/// Varsayılan sunucu LocalDB'dir; KURTAKIP_TEST_SQLSERVER ortam değişkeniyle başka bir sunucu verilebilir
/// (veritabanı adı içermeyen bağlantı dizesi). Uzak üretim veritabanına asla dokunulmaz.
/// </summary>
public sealed class SqlServerTestDatabase : IAsyncLifetime
{
    private const string ServerEnvironmentVariable = "KURTAKIP_TEST_SQLSERVER";
    private const string DefaultServer = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=30";

    private static readonly Lazy<bool> Available = new(CheckAvailability);

    public SqlServerTestDatabase()
    {
        var builder = new SqlConnectionStringBuilder(ServerConnectionString)
        {
            InitialCatalog = $"KurTakipTests_{Guid.NewGuid():N}",
        };
        ConnectionString = builder.ConnectionString;
    }

    public static bool IsAvailable => Available.Value;

    public string ConnectionString { get; }

    private static string ServerConnectionString =>
        Environment.GetEnvironmentVariable(ServerEnvironmentVariable) is { Length: > 0 } value ? value : DefaultServer;

    public ExchangeRateDbContext CreateContext(params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<ExchangeRateDbContext>()
            .UseSqlServer(ConnectionString, sql => sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(1), null))
            .AddInterceptors(interceptors)
            .Options;
        return new ExchangeRateDbContext(options);
    }

    /// <summary>Testler arasında tabloları başlangıç (seed) durumuna döndürür.</summary>
    public async Task ResetAsync()
    {
        await using var db = CreateContext();
        await db.Database.ExecuteSqlRawAsync("""
            DELETE FROM CurrencyRate;
            DELETE FROM BankSyncHistory;
            DELETE FROM Currency WHERE Id > 5;
            UPDATE Currency SET IsActive = 1;
            UPDATE Currency SET Name = N'Amerikan doları' WHERE Code = 'USD';
            UPDATE Currency SET Name = N'Euro' WHERE Code = 'EUR';
            """);
    }

    public async Task InitializeAsync()
    {
        if (!IsAvailable)
        {
            return;
        }

        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (!IsAvailable)
        {
            return;
        }

        await using var db = CreateContext();
        await db.Database.EnsureDeletedAsync();
    }

    private static bool CheckAvailability()
    {
        try
        {
            using var connection = new SqlConnection(ServerConnectionString);
            connection.Open();
            return true;
        }
        catch (SqlException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}

/// <summary>SQL Server test sunucusu yoksa testi atlar (hata vermez).</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (!SqlServerTestDatabase.IsAvailable)
        {
            Skip = "SQL Server test sunucusu (LocalDB veya KURTAKIP_TEST_SQLSERVER) bulunamadı.";
        }
    }
}

/// <summary>SQL Server test sunucusu yoksa veri odaklı testi atlar (hata vermez).</summary>
public sealed class SqlServerTheoryAttribute : TheoryAttribute
{
    public SqlServerTheoryAttribute()
    {
        if (!SqlServerTestDatabase.IsAvailable)
        {
            Skip = "SQL Server test sunucusu (LocalDB veya KURTAKIP_TEST_SQLSERVER) bulunamadı.";
        }
    }
}

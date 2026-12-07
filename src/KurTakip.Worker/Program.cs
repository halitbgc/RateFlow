using System.Globalization;
using KurTakip.Infrastructure;
using KurTakip.Worker;
using Serilog;

// Windows Service olarak çalışırken çalışma dizini System32 olur; göreli log yolunun (logs/)
// uygulama klasörüne yazılması için çalışma dizini uygulama klasörüne alınır.
Directory.SetCurrentDirectory(AppContext.BaseDirectory);

// Türkçe karakterlerin konsolda (ve servis loglarında) bozulmaması için.
Console.OutputEncoding = System.Text.Encoding.UTF8;

// Konfigürasyon okunmadan önce oluşan hatalar da loglanabilsin diye geçici (bootstrap) logger.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
    .WriteTo.File("logs/kurtakip-startup-.log", formatProvider: CultureInfo.InvariantCulture, rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7)
    .CreateBootstrapLogger();

AppDomain.CurrentDomain.UnhandledException += (_, e) =>
    Log.Fatal(e.ExceptionObject as Exception, "Yakalanmamış uygulama hatası (IsTerminating: {IsTerminating})", e.IsTerminating);
TaskScheduler.UnobservedTaskException += (_, e) =>
{
    Log.Error(e.Exception, "Gözlemlenmemiş task hatası");
    e.SetObserved();
};

// "--send-test-notification": bildirim kanalını doğrulamak için test mesajı gönderir ve çıkar (worker başlatılmaz).
const string SendTestNotificationArg = "--send-test-notification";
var sendTestNotification = args.Contains(SendTestNotificationArg, StringComparer.OrdinalIgnoreCase);
args = [.. args.Where(a => !string.Equals(a, SendTestNotificationArg, StringComparison.OrdinalIgnoreCase))];

try
{
    var builder = Host.CreateApplicationBuilder(args);

    Log.Information(
        "KurTakip uygulaması başlatılıyor. Ortam: {Environment}, Sürüm: {Version}, Klasör: {BaseDirectory}",
        builder.Environment.EnvironmentName,
        typeof(Program).Assembly.GetName().Version,
        AppContext.BaseDirectory);

    builder.Services.AddSerilog((services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    // Windows Service olarak çalıştırıldığında servis yaşam döngüsü bağlanır; konsoldan çalıştırıldığında etkisizdir.
    builder.Services.AddWindowsService(options => options.ServiceName = "KurTakip");
    builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(30));

    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddHostedService<ExchangeRateWorker>();

    var host = builder.Build();

    if (sendTestNotification)
    {
        return await TestNotification.SendAsync(host.Services);
    }

    await host.RunAsync();

    Log.Information("KurTakip uygulaması düzgün şekilde kapandı");
    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    // Konfigürasyon/doğrulama hataları (ör. eksik bağlantı dizesi, geçersiz ayar) burada yakalanır.
    Log.Fatal(ex, "KurTakip uygulaması beklenmeyen bir hata nedeniyle sonlandı");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

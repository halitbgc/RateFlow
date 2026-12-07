using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KurTakip.Tests.Persistence;

/// <summary>
/// SQL komutları transaction içinde çalıştıktan sonra, commit'ten önce hata fırlatır.
/// Rollback'in gerçekten yapıldığını doğrulamak için kullanılır.
/// </summary>
internal sealed class FailingSaveChangesInterceptor : SaveChangesInterceptor
{
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Simüle edilmiş veritabanı hatası");
}

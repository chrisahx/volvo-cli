using Microsoft.EntityFrameworkCore;
using Volvo.Cli.Auth;

namespace Volvo.Cli.Storage;

internal sealed class VehicleSelection(LocalStore store)
{
    internal async Task<string?> GetAsync(Guid identity, CancellationToken ct)
    {
        await using var stateLock = await store.LockAsync(ct);
        await using var db = await store.OpenAsync(ct);
        await CheckIdentityAsync(db, identity, ct);
        return (await db.Selections.SingleOrDefaultAsync(ct))?.Vin;
    }

    internal async Task SaveAsync(Guid identity, string vin, CancellationToken ct)
    {
        await using var stateLock = await store.LockAsync(ct);
        await using var db = await store.OpenAsync(ct);
        await CheckIdentityAsync(db, identity, ct);
        var selection = await db.Selections.SingleOrDefaultAsync(ct);
        if (selection is null)
            db.Selections.Add(new Selection { Vin = vin });
        else
            selection.Vin = vin;
        await db.SaveChangesAsync(ct);
    }

    private static async Task CheckIdentityAsync(
        LocalDatabase db,
        Guid identity,
        CancellationToken ct
    )
    {
        if (!await db.Credentials.AnyAsync(x => x.Identity == identity, ct))
            throw new LoginRequiredException("The saved account changed. Retry the command.");
    }
}

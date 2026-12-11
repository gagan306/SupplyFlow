using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QuestPDF.Infrastructure;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Barcode.Domain;
using SupplyFlow.Modules.Barcode.Generation;
using SupplyFlow.Modules.Barcode.Infrastructure;

namespace SupplyFlow.Modules.Barcode;

public sealed class BarcodeOverviewReader(BarcodeDbContext db) : IBarcodeOverviewReader
{
    public async Task<BarcodeOverviewDto> GetOverviewAsync(long? organizationId, CancellationToken ct)
    {
        var codes = db.Barcodes.AsNoTracking().Where(x => x.IsActive);
        var total = await codes.CountAsync(ct);
        var qr = await codes.CountAsync(x => x.Symbology == BarcodeSymbology.QR, ct);
        var c128 = await codes.CountAsync(x => x.Symbology == BarcodeSymbology.Code128, ct);
        var batches = await db.LabelBatches.AsNoTracking().CountAsync(ct);

        return new BarcodeOverviewDto(total, qr, c128, batches);
    }
}

public static class BarcodeModuleExtensions
{
    public static IServiceCollection AddBarcodeModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<BarcodeDbContext>(configuration, BarcodeDbContext.Schema);
        services.AddScoped<IBarcodeOverviewReader, BarcodeOverviewReader>();
        services.AddSingleton<BarcodeImageGenerator>();
        services.AddSingleton<BarcodePdfGenerator>();

        // QuestPDF Community licence: free for open-source / non-commercial projects.
        QuestPDF.Settings.License = LicenseType.Community;

        return services;
    }
}

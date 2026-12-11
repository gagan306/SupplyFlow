using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Assets.Domain;
using SupplyFlow.Modules.Assets.Infrastructure;
using SupplyFlow.Modules.Audit.Domain;
using SupplyFlow.Modules.Audit.Infrastructure;
using SupplyFlow.Modules.Barcode.Domain;
using SupplyFlow.Modules.Barcode.Infrastructure;
using SupplyFlow.Modules.Catalog.Domain;
using SupplyFlow.Modules.Catalog.Infrastructure;
using SupplyFlow.Modules.Identity.Domain;
using SupplyFlow.Modules.Identity.Infrastructure;
using SupplyFlow.Modules.Loans.Domain;
using SupplyFlow.Modules.Loans.Infrastructure;
using SupplyFlow.Modules.Notifications.Domain;
using SupplyFlow.Modules.Notifications.Infrastructure;
using SupplyFlow.Modules.Organization.Domain;
using SupplyFlow.Modules.Organization.Infrastructure;
using SupplyFlow.Modules.Requests.Domain;
using SupplyFlow.Modules.Requests.Infrastructure;
using SupplyFlow.Modules.Stock.Domain;
using SupplyFlow.Modules.Stock.Infrastructure;

namespace SupplyFlow.Api.Persistence;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider rootServices, IWebHostEnvironment env, IConfiguration config)
    {
        using var scope = rootServices.CreateScope();
        var sp = scope.ServiceProvider;
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseInitializer");
        var tenantCtx = sp.GetRequiredService<MutableTenantContext>();
        tenantCtx.SetSystemMigrationScope(null);

        if (config.UsesSqlite())
        {
            // Local development fallback: build the schema from the model. Each module has
            // its own SQLite file, mirroring the one-schema-per-module design.
            await sp.GetRequiredService<IdentityDbContext>().Database.EnsureCreatedAsync();
            await sp.GetRequiredService<OrganizationDbContext>().Database.EnsureCreatedAsync();
            await sp.GetRequiredService<CatalogDbContext>().Database.EnsureCreatedAsync();
            await sp.GetRequiredService<BarcodeDbContext>().Database.EnsureCreatedAsync();
            await sp.GetRequiredService<StockDbContext>().Database.EnsureCreatedAsync();
            await sp.GetRequiredService<AssetDbContext>().Database.EnsureCreatedAsync();
            await sp.GetRequiredService<LoanDbContext>().Database.EnsureCreatedAsync();
            await sp.GetRequiredService<RequestDbContext>().Database.EnsureCreatedAsync();
            await sp.GetRequiredService<NotifyDbContext>().Database.EnsureCreatedAsync();
            await sp.GetRequiredService<AuditDbContext>().Database.EnsureCreatedAsync();
            logger.LogInformation("Using SQLite development database (no SQL Server required).");
        }
        else
        {
            // Migrate all 10 module DbContexts in dependency-free order
            await sp.GetRequiredService<IdentityDbContext>().Database.MigrateAsync();
            await sp.GetRequiredService<OrganizationDbContext>().Database.MigrateAsync();
            await sp.GetRequiredService<CatalogDbContext>().Database.MigrateAsync();
            await sp.GetRequiredService<BarcodeDbContext>().Database.MigrateAsync();
            await sp.GetRequiredService<StockDbContext>().Database.MigrateAsync();
            await sp.GetRequiredService<AssetDbContext>().Database.MigrateAsync();
            await sp.GetRequiredService<LoanDbContext>().Database.MigrateAsync();
            await sp.GetRequiredService<RequestDbContext>().Database.MigrateAsync();
            await sp.GetRequiredService<NotifyDbContext>().Database.MigrateAsync();
            await sp.GetRequiredService<AuditDbContext>().Database.MigrateAsync();
        }

        var allowDemo = env.IsDevelopment() ||
            string.Equals(config["SUPPLYFLOW_ALLOW_DEMO_SEED"], "true", StringComparison.OrdinalIgnoreCase);

        if (allowDemo)
        {
            await SeedDevelopmentDataAsync(sp, tenantCtx, logger);
        }
    }

    private static async Task SeedDevelopmentDataAsync(
        IServiceProvider sp,
        MutableTenantContext tenantCtx,
        ILogger logger)
    {
        var roleManager = sp.GetRequiredService<RoleManager<AppRole>>();
        foreach (var roleName in RoleNames.All)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new AppRole
                {
                    Name = roleName,
                    Description = $"Built-in {roleName} role"
                });
            }
        }

        var orgDb = sp.GetRequiredService<OrganizationDbContext>();
        if (await orgDb.Organizations.IgnoreQueryFilters().AnyAsync())
        {
            logger.LogInformation("Development seed already present; skipping.");
            return;
        }

        logger.LogInformation("Seeding SupplyFlow development organizations, unit tree, users, and operational records...");

        // 1. Organizations
        var org1 = new OrganizationEntity { Name = "Nepal Horizon Logistics", Slug = "nepal-horizon", CreatedBy = "seed" };
        var org2 = new OrganizationEntity { Name = "Everest Care Network", Slug = "everest-care", CreatedBy = "seed" };
        orgDb.Organizations.AddRange(org1, org2);
        await orgDb.SaveChangesAsync();

        // 2. Hierarchical OrgUnits for Org 1 (HeadOffice -> Region -> Branch -> Department)
        var ho = new OrgUnit { OrganizationId = org1.Id, Name = "Kathmandu Head Office", Code = "HO-01", UnitType = OrgUnitType.HeadOffice, Depth = 0, Path = "/tmp/", CreatedBy = "seed" };
        orgDb.OrgUnits.Add(ho);
        await orgDb.SaveChangesAsync();
        ho.Path = $"/{ho.Id}/";

        var bagmati = new OrgUnit { OrganizationId = org1.Id, ParentId = ho.Id, Name = "Bagmati Region", Code = "REG-BAG", UnitType = OrgUnitType.Region, Depth = 1, Path = $"{ho.Path}tmp/", CreatedBy = "seed" };
        orgDb.OrgUnits.Add(bagmati);
        await orgDb.SaveChangesAsync();
        bagmati.Path = $"{ho.Path}{bagmati.Id}/";

        var ktmBranch = new OrgUnit { OrganizationId = org1.Id, ParentId = bagmati.Id, Name = "Kathmandu Central Branch", Code = "BR-KTM", UnitType = OrgUnitType.Branch, Depth = 2, Path = $"{bagmati.Path}tmp/", CreatedBy = "seed" };
        var pkrBranch = new OrgUnit { OrganizationId = org1.Id, ParentId = bagmati.Id, Name = "Pokhara Lakeside Branch", Code = "BR-PKR", UnitType = OrgUnitType.Branch, Depth = 2, Path = $"{bagmati.Path}tmp/", CreatedBy = "seed" };
        orgDb.OrgUnits.AddRange(ktmBranch, pkrBranch);
        await orgDb.SaveChangesAsync();
        ktmBranch.Path = $"{bagmati.Path}{ktmBranch.Id}/";
        pkrBranch.Path = $"{bagmati.Path}{pkrBranch.Id}/";

        var itDept = new OrgUnit { OrganizationId = org1.Id, ParentId = ktmBranch.Id, Name = "IT & Systems Department", Code = "DEP-IT", UnitType = OrgUnitType.Department, Depth = 3, Path = $"{ktmBranch.Path}tmp/", CreatedBy = "seed" };
        var opsDept = new OrgUnit { OrganizationId = org1.Id, ParentId = pkrBranch.Id, Name = "Field Operations Dept", Code = "DEP-OPS", UnitType = OrgUnitType.Department, Depth = 3, Path = $"{pkrBranch.Path}tmp/", CreatedBy = "seed" };
        orgDb.OrgUnits.AddRange(itDept, opsDept);

        // Org 2 Unit
        var org2Ho = new OrgUnit { OrganizationId = org2.Id, Name = "Everest HQ", Code = "EV-HO", UnitType = OrgUnitType.HeadOffice, Depth = 0, Path = "/tmp/", CreatedBy = "seed" };
        orgDb.OrgUnits.Add(org2Ho);
        await orgDb.SaveChangesAsync();
        itDept.Path = $"{ktmBranch.Path}{itDept.Id}/";
        opsDept.Path = $"{pkrBranch.Path}{opsDept.Id}/";
        org2Ho.Path = $"/{org2Ho.Id}/";

        // 3. Locations
        var locCentral = new Location { OrganizationId = org1.Id, OrgUnitId = ho.Id, Name = "HQ Central Warehouse", LocationType = LocationType.CentralStore, Address = "Durbar Marg, Kathmandu", IsStore = true, CreatedBy = "seed" };
        var locRegion = new Location { OrganizationId = org1.Id, OrgUnitId = bagmati.Id, Name = "Bagmati Regional Hub", LocationType = LocationType.Warehouse, Address = "Kalanki Ring Road, Kathmandu", IsStore = true, CreatedBy = "seed" };
        var locKtm = new Location { OrganizationId = org1.Id, OrgUnitId = ktmBranch.Id, Name = "Kathmandu Branch Store", LocationType = LocationType.BranchStore, Address = "Patan Dhoka, Lalitpur", IsStore = true, CreatedBy = "seed" };
        var locPkr = new Location { OrganizationId = org1.Id, OrgUnitId = pkrBranch.Id, Name = "Pokhara Branch Store", LocationType = LocationType.BranchStore, Address = "Lakeside Rd 6, Pokhara", IsStore = true, CreatedBy = "seed" };
        var locItLab = new Location { OrganizationId = org1.Id, OrgUnitId = itDept.Id, Name = "IT Equipment Room", LocationType = LocationType.Office, Address = "HQ Floor 3", IsStore = false, CreatedBy = "seed" };
        var locOrg2 = new Location { OrganizationId = org2.Id, OrgUnitId = org2Ho.Id, Name = "Everest Central Depot", LocationType = LocationType.CentralStore, Address = "Biratnagar", IsStore = true, CreatedBy = "seed" };
        orgDb.Locations.AddRange(locCentral, locRegion, locKtm, locPkr, locItLab, locOrg2);
        await orgDb.SaveChangesAsync();

        // 4. Users & Unit-Scoped Roles
        var userManager = sp.GetRequiredService<UserManager<AppUser>>();
        var identityDb = sp.GetRequiredService<IdentityDbContext>();

        async Task<AppUser> CreateUserAsync(string email, string fullName, string empCode, long? orgId, long? unitId, string roleName)
        {
            var user = new AppUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = fullName,
                EmployeeCode = empCode,
                OrganizationId = orgId,
                OrgUnitId = unitId,
                IsActive = true,
                CreatedBy = "seed"
            };
            var res = await userManager.CreateAsync(user, "SupplyFlow!2026");
            if (!res.Succeeded)
            {
                throw new InvalidOperationException($"Seed user failed: {string.Join(", ", res.Errors.Select(e => e.Description))}");
            }
            await userManager.AddToRoleAsync(user, roleName);
            if (orgId.HasValue && unitId.HasValue)
            {
                identityDb.UserUnitRoles.Add(new UserUnitRole
                {
                    UserId = user.Id,
                    OrganizationId = orgId.Value,
                    OrgUnitId = unitId.Value,
                    RoleName = roleName,
                    GrantedBy = user.Id,
                    CreatedBy = "seed"
                });
            }
            return user;
        }

        var platformAdmin = await CreateUserAsync("platform@supplyflow.local", "Aarav Shrestha (Platform)", "EMP-001", null, null, RoleNames.PlatformAdmin);
        var orgAdmin = await CreateUserAsync("orgadmin@horizon.local", "Sita Adhikari (Org Admin)", "EMP-101", org1.Id, ho.Id, RoleNames.OrganizationAdmin);
        var unitMgr = await CreateUserAsync("manager.bagmati@horizon.local", "Ramesh Thapa (Bagmati Mgr)", "EMP-201", org1.Id, bagmati.Id, RoleNames.UnitManager);
        var storeKeeper = await CreateUserAsync("store.pokhara@horizon.local", "Bikash Gurung (Pokhara Store)", "EMP-301", org1.Id, pkrBranch.Id, RoleNames.StoreKeeper);
        var staffUser = await CreateUserAsync("staff.ktm@horizon.local", "Prativa Rai (IT Staff)", "EMP-401", org1.Id, itDept.Id, RoleNames.Staff);
        var org2Admin = await CreateUserAsync("admin@everest.local", "Nabin Koirala (Everest Admin)", "EMP-901", org2.Id, org2Ho.Id, RoleNames.OrganizationAdmin);
        await identityDb.SaveChangesAsync();

        // Scope subsequent seeding to Org 1
        tenantCtx.SetSystemMigrationScope(org1.Id);

        // 5. Catalog
        var catDb = sp.GetRequiredService<CatalogDbContext>();
        var catOffice = new Category { OrganizationId = org1.Id, Name = "Office Consumables", CreatedBy = "seed" };
        var catElectronics = new Category { OrganizationId = org1.Id, Name = "IT & Reusable Equipment", CreatedBy = "seed" };
        var catSafety = new Category { OrganizationId = org1.Id, Name = "Field & Safety Gear", CreatedBy = "seed" };
        catDb.Categories.AddRange(catOffice, catElectronics, catSafety);

        var uomReam = new UnitOfMeasure { OrganizationId = org1.Id, Name = "Ream (500 Sheets)", Symbol = "REAM", CreatedBy = "seed" };
        var uomPiece = new UnitOfMeasure { OrganizationId = org1.Id, Name = "Piece", Symbol = "PCS", CreatedBy = "seed" };
        var uomBox = new UnitOfMeasure { OrganizationId = org1.Id, Name = "Box", Symbol = "BOX", CreatedBy = "seed" };
        catDb.UnitsOfMeasure.AddRange(uomReam, uomPiece, uomBox);
        await catDb.SaveChangesAsync();

        var sup1 = new Supplier { OrganizationId = org1.Id, Name = "Himalayan Office Tech Pvt. Ltd.", ContactName = "Kiran Joshi", Phone = "+977-1-4421900", Email = "sales@himalayantech.np", Address = "Putalisadak, Kathmandu", CreatedBy = "seed" };
        var sup2 = new Supplier { OrganizationId = org1.Id, Name = "Annapurna Logistics Supply", ContactName = "Meera Pun", Phone = "+977-61-521840", Email = "orders@annapurnasupply.np", Address = "Chipledhunga, Pokhara", CreatedBy = "seed" };
        catDb.Suppliers.AddRange(sup1, sup2);

        var itemPaper = new Item { OrganizationId = org1.Id, CategoryId = catOffice.Id, UomId = uomReam.Id, Name = "A4 Copier Paper 80gsm", Sku = "CON-PAP-A4", Description = "Standard multipurpose A4 printer paper", ItemKind = ItemKind.Consumable, ReorderLevel = 25, CreatedBy = "seed" };
        var itemToner = new Item { OrganizationId = org1.Id, CategoryId = catOffice.Id, UomId = uomBox.Id, Name = "LaserJet Black Toner Cartridge", Sku = "CON-TON-85A", Description = "High-yield black toner box", ItemKind = ItemKind.Consumable, ReorderLevel = 10, CreatedBy = "seed" };
        var itemGloves = new Item { OrganizationId = org1.Id, CategoryId = catSafety.Id, UomId = uomBox.Id, Name = "Nitrile Inspection Gloves (Box/100)", Sku = "CON-SAF-GLV", Description = "Powder-free protective gloves", ItemKind = ItemKind.Consumable, ReorderLevel = 15, CreatedBy = "seed" };
        var itemLaptop = new Item { OrganizationId = org1.Id, CategoryId = catElectronics.Id, UomId = uomPiece.Id, Name = "ThinkPad T14 Field Laptop", Sku = "AST-LAP-T14", Description = "14-inch business laptop for branch operations", ItemKind = ItemKind.Reusable, ReorderLevel = 2, CreatedBy = "seed" };
        var itemProjector = new Item { OrganizationId = org1.Id, CategoryId = catElectronics.Id, UomId = uomPiece.Id, Name = "Epson Portable Projector", Sku = "AST-PRJ-X41", Description = "Conference & training projector", ItemKind = ItemKind.Reusable, ReorderLevel = 1, CreatedBy = "seed" };
        var itemScanner = new Item { OrganizationId = org1.Id, CategoryId = catElectronics.Id, UomId = uomPiece.Id, Name = "Zebra Handheld Barcode Scanner", Sku = "AST-SCN-Z20", Description = "2D QR/Code128 wireless scanner", ItemKind = ItemKind.Reusable, ReorderLevel = 2, CreatedBy = "seed" };
        catDb.Items.AddRange(itemPaper, itemToner, itemGloves, itemLaptop, itemProjector, itemScanner);
        await catDb.SaveChangesAsync();

        catDb.ItemExternalCodes.Add(new ItemExternalCode { OrganizationId = org1.Id, ItemId = itemPaper.Id, Code = "8901234567890", CreatedBy = "seed" });
        await catDb.SaveChangesAsync();

        // 6. Stock (Consumables)
        var stockDb = sp.GetRequiredService<StockDbContext>();
        var receipt = new GoodsReceipt { OrganizationId = org1.Id, LocationId = locCentral.Id, SupplierId = sup1.Id, ReceiptNumber = "GRN-2026-0001", ReceivedAt = DateTime.UtcNow.AddDays(-12), ReceivedBy = storeKeeper.Id, CreatedBy = "seed" };
        stockDb.GoodsReceipts.Add(receipt);
        await stockDb.SaveChangesAsync();

        stockDb.GoodsReceiptLines.AddRange(
            new GoodsReceiptLine { OrganizationId = org1.Id, ReceiptId = receipt.Id, ItemId = itemPaper.Id, Quantity = 160, UnitCost = 620, CreatedBy = "seed" },
            new GoodsReceiptLine { OrganizationId = org1.Id, ReceiptId = receipt.Id, ItemId = itemToner.Id, Quantity = 28, UnitCost = 4200, CreatedBy = "seed" });

        stockDb.StockBalances.AddRange(
            new StockBalance { OrganizationId = org1.Id, ItemId = itemPaper.Id, LocationId = locCentral.Id, Quantity = 120, ReservedQty = 20, CreatedBy = "seed" },
            new StockBalance { OrganizationId = org1.Id, ItemId = itemToner.Id, LocationId = locCentral.Id, Quantity = 24, ReservedQty = 4, CreatedBy = "seed" },
            new StockBalance { OrganizationId = org1.Id, ItemId = itemPaper.Id, LocationId = locPkr.Id, Quantity = 18, ReservedQty = 0, CreatedBy = "seed" },
            new StockBalance { OrganizationId = org1.Id, ItemId = itemToner.Id, LocationId = locPkr.Id, Quantity = 6, ReservedQty = 2, CreatedBy = "seed" },
            new StockBalance { OrganizationId = org1.Id, ItemId = itemGloves.Id, LocationId = locPkr.Id, Quantity = 11, ReservedQty = 0, CreatedBy = "seed" });

        stockDb.StockMovements.AddRange(
            new StockMovement { OrganizationId = org1.Id, ItemId = itemPaper.Id, LocationId = locCentral.Id, MovementType = StockMovementType.Receive, Quantity = 160, ReferenceType = "GoodsReceipt", ReferenceId = receipt.Id, Note = "Initial HQ procurement", CreatedBy = "seed", CreatedAt = DateTime.UtcNow.AddDays(-12) },
            new StockMovement { OrganizationId = org1.Id, ItemId = itemPaper.Id, LocationId = locCentral.Id, MovementType = StockMovementType.TransferOut, Quantity = -40, ReferenceType = "Shipment", ReferenceId = 1, Note = "Dispatched to branches", CreatedBy = "seed", CreatedAt = DateTime.UtcNow.AddDays(-5) },
            new StockMovement { OrganizationId = org1.Id, ItemId = itemPaper.Id, LocationId = locPkr.Id, MovementType = StockMovementType.TransferIn, Quantity = 25, ReferenceType = "Shipment", ReferenceId = 1, Note = "Pokhara receipt confirmed", CreatedBy = "seed", CreatedAt = DateTime.UtcNow.AddDays(-4) },
            new StockMovement { OrganizationId = org1.Id, ItemId = itemPaper.Id, LocationId = locPkr.Id, MovementType = StockMovementType.Issue, Quantity = -7, ReferenceType = "DepartmentIssue", ReferenceId = null, Note = "Issued to Operations", CreatedBy = "seed", CreatedAt = DateTime.UtcNow.AddDays(-2) });
        await stockDb.SaveChangesAsync();

        // 7. Assets (Reusable items)
        var assetDb = sp.GetRequiredService<AssetDbContext>();
        var a1 = new Asset { OrganizationId = org1.Id, ItemId = itemLaptop.Id, AssetTag = "SF-LAP-001", SerialNumber = "PF3X9901", LocationId = locItLab.Id, Status = AssetStatus.CheckedOut, Condition = AssetCondition.Good, PurchaseDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(-8)), PurchaseCost = 145000, WarrantyUntil = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(2)), CreatedBy = "seed" };
        var a2 = new Asset { OrganizationId = org1.Id, ItemId = itemLaptop.Id, AssetTag = "SF-LAP-002", SerialNumber = "PF3X9902", LocationId = locPkr.Id, Status = AssetStatus.Available, Condition = AssetCondition.New, PurchaseDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(-3)), PurchaseCost = 148000, WarrantyUntil = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(2)), CreatedBy = "seed" };
        var a3 = new Asset { OrganizationId = org1.Id, ItemId = itemProjector.Id, AssetTag = "SF-PRJ-001", SerialNumber = "EPS-88210", LocationId = locPkr.Id, Status = AssetStatus.CheckedOut, Condition = AssetCondition.Good, PurchaseDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(-14)), PurchaseCost = 72000, CreatedBy = "seed" };
        var a4 = new Asset { OrganizationId = org1.Id, ItemId = itemScanner.Id, AssetTag = "SF-SCN-001", SerialNumber = "ZBR-44109", LocationId = locPkr.Id, Status = AssetStatus.Available, Condition = AssetCondition.New, PurchaseDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(-2)), PurchaseCost = 28500, CreatedBy = "seed" };
        var a5 = new Asset { OrganizationId = org1.Id, ItemId = itemScanner.Id, AssetTag = "SF-SCN-002", SerialNumber = "ZBR-44110", LocationId = locCentral.Id, Status = AssetStatus.Maintenance, Condition = AssetCondition.Fair, PurchaseDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(-18)), PurchaseCost = 26000, CreatedBy = "seed" };
        assetDb.Assets.AddRange(a1, a2, a3, a4, a5);
        await assetDb.SaveChangesAsync();

        assetDb.MaintenanceLogs.Add(new MaintenanceLog { OrganizationId = org1.Id, AssetId = a5.Id, MaintenanceType = "Battery & Trigger Repair", Description = "Replaced scanner trigger spring", Cost = 2400, PerformedAt = DateTime.UtcNow.AddDays(-3), NextDueAt = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(6)), PerformedBy = storeKeeper.Id, CreatedBy = "seed" });
        assetDb.AssetStatusHistory.Add(new AssetStatusHistory { OrganizationId = org1.Id, AssetId = a1.Id, FromStatus = AssetStatus.Available, ToStatus = AssetStatus.CheckedOut, Reason = "Checked out to IT Staff via QR scan", ChangedBy = storeKeeper.Id, ChangedAt = DateTime.UtcNow.AddDays(-6), CreatedBy = "seed" });
        await assetDb.SaveChangesAsync();

        // 8. Barcodes
        var barcodeDb = sp.GetRequiredService<BarcodeDbContext>();
        barcodeDb.Barcodes.AddRange(
            new BarcodeRecord { OrganizationId = org1.Id, Code = "USR-EMP-401", Symbology = BarcodeSymbology.QR, TargetType = BarcodeTargetType.User, TargetId = staffUser.Id, CreatedBy = "seed" },
            new BarcodeRecord { OrganizationId = org1.Id, Code = "LOC-PKR-STORE", Symbology = BarcodeSymbology.QR, TargetType = BarcodeTargetType.Location, TargetId = locPkr.Id, CreatedBy = "seed" },
            new BarcodeRecord { OrganizationId = org1.Id, Code = "AST-SF-LAP-001", Symbology = BarcodeSymbology.Code128, TargetType = BarcodeTargetType.Asset, TargetId = a1.Id, CreatedBy = "seed" },
            new BarcodeRecord { OrganizationId = org1.Id, Code = "AST-SF-LAP-002", Symbology = BarcodeSymbology.QR, TargetType = BarcodeTargetType.Asset, TargetId = a2.Id, CreatedBy = "seed" },
            new BarcodeRecord { OrganizationId = org1.Id, Code = "ITM-CON-PAP-A4", Symbology = BarcodeSymbology.Code128, TargetType = BarcodeTargetType.Item, TargetId = itemPaper.Id, CreatedBy = "seed" });
        barcodeDb.LabelBatches.Add(new LabelBatch { OrganizationId = org1.Id, Count = 24, FileUrl = "/api/v1/barcode/batches/1/pdf", CreatedBy = "seed" });
        await barcodeDb.SaveChangesAsync();

        // 9. Loans
        var loanDb = sp.GetRequiredService<LoanDbContext>();
        loanDb.Loans.AddRange(
            new Loan { OrganizationId = org1.Id, AssetId = a1.Id, BorrowerUserId = staffUser.Id, IssuedBy = storeKeeper.Id, IssuedAt = DateTime.UtcNow.AddDays(-6), DueAt = DateTime.UtcNow.AddDays(8), ConditionOut = "Good", Status = LoanStatus.Open, Note = "Field audit travel kit", CreatedBy = "seed" },
            new Loan { OrganizationId = org1.Id, AssetId = a3.Id, BorrowerUserId = unitMgr.Id, IssuedBy = storeKeeper.Id, IssuedAt = DateTime.UtcNow.AddDays(-15), DueAt = DateTime.UtcNow.AddDays(-2), ConditionOut = "Good", Status = LoanStatus.Overdue, Note = "Pokhara stakeholder briefing", CreatedBy = "seed" });
        loanDb.Reservations.Add(new Reservation { OrganizationId = org1.Id, AssetId = a2.Id, UserId = staffUser.Id, FromDate = DateTime.UtcNow.AddDays(2), ToDate = DateTime.UtcNow.AddDays(5), Status = ReservationStatus.Confirmed, CreatedBy = "seed" });
        await loanDb.SaveChangesAsync();

        // 10. Supply Requests & Shipments
        var reqDb = sp.GetRequiredService<RequestDbContext>();
        var req1 = new SupplyRequest { OrganizationId = org1.Id, RequestNumber = "SR-2026-0101", RequestingUnitId = pkrBranch.Id, SupplyingUnitId = bagmati.Id, RequestedBy = storeKeeper.Id, Priority = RequestPriority.High, Status = SupplyRequestStatus.Submitted, Reason = "Monthly toner and paper replenishment", SubmittedAt = DateTime.UtcNow.AddHours(-18), CreatedBy = "seed" };
        var req2 = new SupplyRequest { OrganizationId = org1.Id, RequestNumber = "SR-2026-0102", RequestingUnitId = itDept.Id, SupplyingUnitId = ktmBranch.Id, RequestedBy = staffUser.Id, Priority = RequestPriority.Normal, Status = SupplyRequestStatus.Dispatched, Reason = "New onboarding scanner & paper", SubmittedAt = DateTime.UtcNow.AddDays(-3), CreatedBy = "seed" };
        var req3 = new SupplyRequest { OrganizationId = org1.Id, RequestNumber = "SR-2026-0103", RequestingUnitId = bagmati.Id, SupplyingUnitId = ho.Id, RequestedBy = unitMgr.Id, Priority = RequestPriority.Urgent, Status = SupplyRequestStatus.Escalated, Reason = "Regional hub stock low on A4 paper", SubmittedAt = DateTime.UtcNow.AddDays(-1), CreatedBy = "seed" };
        reqDb.SupplyRequests.AddRange(req1, req2, req3);
        await reqDb.SaveChangesAsync();

        reqDb.SupplyRequestLines.AddRange(
            new SupplyRequestLine { OrganizationId = org1.Id, RequestId = req1.Id, ItemId = itemPaper.Id, RequestedQty = 30, ApprovedQty = 0, DispatchedQty = 0, ReceivedQty = 0, Note = "Running low at Pokhara", CreatedBy = "seed" },
            new SupplyRequestLine { OrganizationId = org1.Id, RequestId = req1.Id, ItemId = itemToner.Id, RequestedQty = 6, ApprovedQty = 0, DispatchedQty = 0, ReceivedQty = 0, CreatedBy = "seed" },
            new SupplyRequestLine { OrganizationId = org1.Id, RequestId = req2.Id, ItemId = itemPaper.Id, RequestedQty = 10, ApprovedQty = 10, DispatchedQty = 10, ReceivedQty = 0, CreatedBy = "seed" });

        var ship1 = new Shipment { OrganizationId = org1.Id, RequestId = req2.Id, FromLocationId = locRegion.Id, ToLocationId = locKtm.Id, Status = ShipmentStatus.Dispatched, DispatchedBy = storeKeeper.Id, DispatchedAt = DateTime.UtcNow.AddHours(-10), CreatedBy = "seed" };
        reqDb.Shipments.Add(ship1);
        await reqDb.SaveChangesAsync();
        reqDb.ShipmentLines.Add(new ShipmentLine { OrganizationId = org1.Id, ShipmentId = ship1.Id, ItemId = itemPaper.Id, Quantity = 10, CreatedBy = "seed" });
        await reqDb.SaveChangesAsync();

        // 11. Notifications & Messaging
        var notifyDb = sp.GetRequiredService<NotifyDbContext>();
        notifyDb.Notifications.AddRange(
            new Notification { OrganizationId = org1.Id, UserId = unitMgr.Id, Type = "SupplyRequestSubmitted", Title = "Approval Needed: SR-2026-0101", Body = "Pokhara Lakeside Branch requested 30 reams A4 paper & 6 toners.", LinkType = "SupplyRequest", LinkId = req1.Id, IsRead = false, CreatedBy = "seed" },
            new Notification { OrganizationId = org1.Id, UserId = storeKeeper.Id, Type = "LoanOverdue", Title = "Overdue Asset: SF-PRJ-001", Body = "Epson Portable Projector loan is 2 days past due date.", LinkType = "Loan", LinkId = 2, IsRead = false, CreatedBy = "seed" },
            new Notification { OrganizationId = org1.Id, UserId = staffUser.Id, Type = "ShipmentDispatched", Title = "Shipment Dispatched for SR-2026-0102", Body = "Your requested supplies are in transit to Kathmandu Branch.", LinkType = "SupplyRequest", LinkId = req2.Id, IsRead = false, CreatedBy = "seed" });

        var conv = new Conversation { OrganizationId = org1.Id, ConversationType = ConversationType.RequestThread, Title = "SR-2026-0101 Coordination", RequestId = req1.Id, CreatedBy = "seed" };
        notifyDb.Conversations.Add(conv);
        await notifyDb.SaveChangesAsync();

        notifyDb.ConversationMembers.AddRange(
            new ConversationMember { OrganizationId = org1.Id, ConversationId = conv.Id, UserId = storeKeeper.Id, CreatedBy = "seed" },
            new ConversationMember { OrganizationId = org1.Id, ConversationId = conv.Id, UserId = unitMgr.Id, CreatedBy = "seed" });
        notifyDb.Messages.Add(new Message { OrganizationId = org1.Id, ConversationId = conv.Id, SenderId = storeKeeper.Id, Body = "Please prioritize the 6 LaserJet toners before Friday.", CreatedBy = "seed" });
        await notifyDb.SaveChangesAsync();

        // 12. Audit & Outbox
        var auditDb = sp.GetRequiredService<AuditDbContext>();
        auditDb.AuditLogs.AddRange(
            new AuditLog { OrganizationId = org1.Id, UserId = orgAdmin.Id, Action = "Organization.Seeded", EntityType = "Organization", EntityId = org1.Id.ToString(), NewValues = "Nepal Horizon Logistics initialized with 4-level unit tree", CreatedBy = "seed" },
            new AuditLog { OrganizationId = org1.Id, UserId = storeKeeper.Id, Action = "Loan.CheckedOut", EntityType = "Loan", EntityId = "1", NewValues = "Asset SF-LAP-001 -> Prativa Rai", CreatedBy = "seed" },
            new AuditLog { OrganizationId = org1.Id, UserId = storeKeeper.Id, Action = "SupplyRequest.Submitted", EntityType = "SupplyRequest", EntityId = req1.Id.ToString(), NewValues = "SR-2026-0101 submitted to Bagmati Region", CreatedBy = "seed" });
        auditDb.OutboxMessages.Add(new OutboxMessage { OrganizationId = org1.Id, EventType = "SupplyRequestSubmittedEvent", Payload = $"{{\"requestId\":{req1.Id},\"requestNumber\":\"SR-2026-0101\"}}", CreatedBy = "seed", ProcessedAt = DateTime.UtcNow });
        await auditDb.SaveChangesAsync();

        logger.LogInformation("Development seed completed successfully.");
    }
}

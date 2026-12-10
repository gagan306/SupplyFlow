using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Audit;
using SupplyFlow.Modules.Organization.Domain;
using SupplyFlow.Modules.Organization.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/organizations")]
[Authorize]
public sealed class OrganizationController(
    OrganizationDbContext db,
    ITenantContext tenantContext,
    IAuditWriter auditWriter) : ControllerBase
{
    public sealed record CreateOrgRequest(string Name, string Slug);
    public sealed record CreateUnitRequest(long? ParentId, string Name, string Code, OrgUnitType UnitType);
    public sealed record CreateLocationRequest(long OrgUnitId, string Name, LocationType LocationType, string Address, bool IsStore);

    [HttpGet]
    [RequirePermission(PermissionNames.OrgRead)]
    public async Task<IActionResult> GetOrganizations(CancellationToken ct)
    {
        var query = tenantContext.IsPlatformAdmin
            ? db.Organizations.IgnoreQueryFilters().AsNoTracking().Where(o => !o.IsDeleted)
            : db.Organizations.AsNoTracking().Where(o => tenantContext.OrganizationId.HasValue && o.Id == tenantContext.OrganizationId.Value);

        var list = await query.OrderBy(o => o.Name).ToListAsync(ct);
        return Ok(list);
    }

    [HttpPost]
    [RequirePermission(PermissionNames.PlatformAdmin)]
    public async Task<IActionResult> CreateOrganization([FromBody] CreateOrgRequest req, CancellationToken ct)
    {
        var slug = req.Slug.Trim().ToLowerInvariant();
        if (await db.Organizations.IgnoreQueryFilters().AnyAsync(o => o.Slug == slug, ct))
        {
            return Conflict(new ProblemDetails { Title = "Organization slug already exists.", Status = 409 });
        }

        var org = new OrganizationEntity
        {
            Name = req.Name.Trim(),
            Slug = slug,
            IsActive = true,
            CreatedBy = tenantContext.UserEmail
        };
        db.Organizations.Add(org);
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(org.Id, tenantContext.UserId, tenantContext.UserEmail, "Organization.Created", "Organization", org.Id.ToString(), $"Name={org.Name}", ct: ct);
        return CreatedAtAction(nameof(GetOrganizations), new { id = org.Id }, org);
    }

    [HttpGet("units")]
    [RequirePermission(PermissionNames.OrgRead)]
    public async Task<IActionResult> GetUnitTree(CancellationToken ct)
    {
        var query = db.OrgUnits.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(tenantContext.ActiveOrgUnitPath))
        {
            query = query.Where(u => u.Path.StartsWith(tenantContext.ActiveOrgUnitPath));
        }
        var units = await query.OrderBy(u => u.Path).ToListAsync(ct);
        return Ok(units);
    }

    [HttpPost("units")]
    [RequirePermission(PermissionNames.OrgManage)]
    public async Task<IActionResult> CreateUnit([FromBody] CreateUnitRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Active organization context is required.", Status = 400 });
        }

        string parentPath = "/";
        int depth = 0;
        if (req.ParentId.HasValue)
        {
            var parent = await db.OrgUnits.FirstOrDefaultAsync(u => u.Id == req.ParentId.Value, ct);
            if (parent is null)
            {
                return NotFound(new ProblemDetails { Title = "Parent unit not found in active organization.", Status = 404 });
            }
            parentPath = parent.Path;
            depth = parent.Depth + 1;
        }

        var unit = new OrgUnit
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            ParentId = req.ParentId,
            Name = req.Name.Trim(),
            Code = req.Code.Trim().ToUpperInvariant(),
            UnitType = req.UnitType,
            Path = $"{parentPath}pending/",
            Depth = depth,
            CreatedBy = tenantContext.UserEmail
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync(ct);
        unit.Path = $"{parentPath}{unit.Id}/";
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(unit.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "OrgUnit.Created", "OrgUnit", unit.Id.ToString(), $"Code={unit.Code},Path={unit.Path}", ct: ct);
        return Ok(unit);
    }

    [HttpGet("locations")]
    [RequirePermission(PermissionNames.OrgRead)]
    public async Task<IActionResult> GetLocations(CancellationToken ct)
    {
        var query = db.Locations.AsNoTracking().AsQueryable();
        if (tenantContext.ScopedUnitIds.Count > 0)
        {
            query = query.Where(l => tenantContext.ScopedUnitIds.Contains(l.OrgUnitId));
        }
        var list = await query.OrderBy(l => l.Name).ToListAsync(ct);
        return Ok(list);
    }

    [HttpPost("locations")]
    [RequirePermission(PermissionNames.OrgManage)]
    public async Task<IActionResult> CreateLocation([FromBody] CreateLocationRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Active organization context is required.", Status = 400 });
        }

        var unitExists = await db.OrgUnits.AnyAsync(u => u.Id == req.OrgUnitId, ct);
        if (!unitExists)
        {
            return NotFound(new ProblemDetails { Title = "Target OrgUnit not found in organization.", Status = 404 });
        }

        var loc = new Location
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            OrgUnitId = req.OrgUnitId,
            Name = req.Name.Trim(),
            LocationType = req.LocationType,
            Address = req.Address.Trim(),
            IsStore = req.IsStore,
            CreatedBy = tenantContext.UserEmail
        };
        db.Locations.Add(loc);
        await db.SaveChangesAsync(ct);
        return Ok(loc);
    }
}

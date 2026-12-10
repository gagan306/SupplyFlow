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
    public sealed record UpdateOrgRequest(string Name, bool IsActive);
    public sealed record CreateUnitRequest(long? ParentId, string Name, string Code, OrgUnitType UnitType);
    public sealed record UpdateUnitRequest(long? ParentId, string Name, string Code, OrgUnitType UnitType, bool IsActive);
    public sealed record CreateLocationRequest(long OrgUnitId, string Name, LocationType LocationType, string Address, bool IsStore);
    public sealed record UpdateLocationRequest(long OrgUnitId, string Name, LocationType LocationType, string Address, bool IsStore, bool IsActive);

    // ------------------------------------------------------------------
    // Organizations
    // ------------------------------------------------------------------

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

    [HttpGet("{id:long}")]
    [RequirePermission(PermissionNames.OrgRead)]
    public async Task<IActionResult> GetOrganization(long id, CancellationToken ct)
    {
        if (!tenantContext.IsPlatformAdmin && tenantContext.OrganizationId != id)
        {
            return Forbid();
        }

        var org = await db.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, ct);
        return org is null
            ? NotFound(new ProblemDetails { Title = "Organization not found.", Status = 404 })
            : Ok(org);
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
        return CreatedAtAction(nameof(GetOrganization), new { id = org.Id }, org);
    }

    [HttpPut("{id:long}")]
    [RequirePermission(PermissionNames.PlatformAdmin)]
    public async Task<IActionResult> UpdateOrganization(long id, [FromBody] UpdateOrgRequest req, CancellationToken ct)
    {
        var org = await db.Organizations.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (org is null)
        {
            return NotFound(new ProblemDetails { Title = "Organization not found.", Status = 404 });
        }

        var oldName = org.Name;
        org.Name = req.Name.Trim();
        org.IsActive = req.IsActive;
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(org.Id, tenantContext.UserId, tenantContext.UserEmail, "Organization.Updated", "Organization", org.Id.ToString(), $"Name={org.Name}, Active={org.IsActive}", $"Name={oldName}", ct: ct);
        return Ok(org);
    }

    [HttpDelete("{id:long}")]
    [RequirePermission(PermissionNames.PlatformAdmin)]
    public async Task<IActionResult> DeleteOrganization(long id, CancellationToken ct)
    {
        var org = await db.Organizations.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (org is null)
        {
            return NotFound(new ProblemDetails { Title = "Organization not found.", Status = 404 });
        }

        org.IsDeleted = true;
        org.IsActive = false;
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(org.Id, tenantContext.UserId, tenantContext.UserEmail, "Organization.Deleted", "Organization", org.Id.ToString(), $"Name={org.Name}", ct: ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Org units
    // ------------------------------------------------------------------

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

    [HttpGet("units/{id:long}")]
    [RequirePermission(PermissionNames.OrgRead)]
    public async Task<IActionResult> GetUnit(long id, CancellationToken ct)
    {
        var unit = await db.OrgUnits.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
        if (unit is null)
        {
            return NotFound(new ProblemDetails { Title = "Unit not found.", Status = 404 });
        }
        if (!IsUnitInScope(unit))
        {
            return Forbid();
        }
        return Ok(unit);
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

        var code = req.Code.Trim().ToUpperInvariant();
        if (await db.OrgUnits.AnyAsync(u => u.Code == code, ct))
        {
            return Conflict(new ProblemDetails { Title = "Unit code already exists in organization.", Status = 409 });
        }

        var unit = new OrgUnit
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            ParentId = req.ParentId,
            Name = req.Name.Trim(),
            Code = code,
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

    [HttpPut("units/{id:long}")]
    [RequirePermission(PermissionNames.OrgManage)]
    public async Task<IActionResult> UpdateUnit(long id, [FromBody] UpdateUnitRequest req, CancellationToken ct)
    {
        var unit = await db.OrgUnits.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (unit is null)
        {
            return NotFound(new ProblemDetails { Title = "Unit not found.", Status = 404 });
        }
        if (!IsUnitInScope(unit))
        {
            return Forbid();
        }

        var code = req.Code.Trim().ToUpperInvariant();
        if (await db.OrgUnits.AnyAsync(u => u.Code == code && u.Id != id, ct))
        {
            return Conflict(new ProblemDetails { Title = "Unit code already exists in organization.", Status = 409 });
        }

        if (req.ParentId == id)
        {
            return BadRequest(new ProblemDetails { Title = "A unit cannot be its own parent.", Status = 400 });
        }

        if (req.ParentId.HasValue)
        {
            var parent = await db.OrgUnits.FirstOrDefaultAsync(u => u.Id == req.ParentId.Value, ct);
            if (parent is null)
            {
                return NotFound(new ProblemDetails { Title = "Parent unit not found in active organization.", Status = 404 });
            }
            if (parent.Path.StartsWith(unit.Path, StringComparison.Ordinal))
            {
                return BadRequest(new ProblemDetails { Title = "A unit cannot be moved under one of its own descendants.", Status = 400 });
            }

            if (unit.ParentId != parent.Id || unit.Depth != parent.Depth + 1)
            {
                await RepathSubtreeAsync(unit, parent.Path, parent.Depth + 1, ct);
            }
        }
        else if (unit.ParentId.HasValue)
        {
            await RepathSubtreeAsync(unit, "/", 0, ct);
        }

        unit.ParentId = req.ParentId;
        unit.Name = req.Name.Trim();
        unit.Code = code;
        unit.UnitType = req.UnitType;
        unit.IsActive = req.IsActive;
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(unit.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "OrgUnit.Updated", "OrgUnit", unit.Id.ToString(), $"Code={unit.Code},Path={unit.Path},Active={unit.IsActive}", ct: ct);
        return Ok(unit);
    }

    [HttpDelete("units/{id:long}")]
    [RequirePermission(PermissionNames.OrgManage)]
    public async Task<IActionResult> DeleteUnit(long id, CancellationToken ct)
    {
        var unit = await db.OrgUnits.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (unit is null)
        {
            return NotFound(new ProblemDetails { Title = "Unit not found.", Status = 404 });
        }
        if (!IsUnitInScope(unit))
        {
            return Forbid();
        }

        var hasChildren = await db.OrgUnits.AnyAsync(u => u.ParentId == id, ct);
        if (hasChildren)
        {
            return Conflict(new ProblemDetails { Title = "Move or remove child units first.", Status = 409 });
        }

        var hasLocations = await db.Locations.AnyAsync(l => l.OrgUnitId == id, ct);
        if (hasLocations)
        {
            return Conflict(new ProblemDetails { Title = "Remove the unit's locations first.", Status = 409 });
        }

        unit.IsDeleted = true;
        unit.IsActive = false;
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(unit.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "OrgUnit.Deleted", "OrgUnit", unit.Id.ToString(), $"Code={unit.Code}", ct: ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Locations
    // ------------------------------------------------------------------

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

    [HttpGet("locations/{id:long}")]
    [RequirePermission(PermissionNames.OrgRead)]
    public async Task<IActionResult> GetLocation(long id, CancellationToken ct)
    {
        var loc = await db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct);
        if (loc is null)
        {
            return NotFound(new ProblemDetails { Title = "Location not found.", Status = 404 });
        }
        if (tenantContext.ScopedUnitIds.Count > 0 && !tenantContext.ScopedUnitIds.Contains(loc.OrgUnitId))
        {
            return Forbid();
        }
        return Ok(loc);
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

        await auditWriter.WriteAsync(loc.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Location.Created", "Location", loc.Id.ToString(), $"Name={loc.Name}", ct: ct);
        return Ok(loc);
    }

    [HttpPut("locations/{id:long}")]
    [RequirePermission(PermissionNames.OrgManage)]
    public async Task<IActionResult> UpdateLocation(long id, [FromBody] UpdateLocationRequest req, CancellationToken ct)
    {
        var loc = await db.Locations.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (loc is null)
        {
            return NotFound(new ProblemDetails { Title = "Location not found.", Status = 404 });
        }
        if (tenantContext.ScopedUnitIds.Count > 0 && !tenantContext.ScopedUnitIds.Contains(loc.OrgUnitId))
        {
            return Forbid();
        }

        if (!await db.OrgUnits.AnyAsync(u => u.Id == req.OrgUnitId, ct))
        {
            return NotFound(new ProblemDetails { Title = "Target OrgUnit not found in organization.", Status = 404 });
        }

        loc.OrgUnitId = req.OrgUnitId;
        loc.Name = req.Name.Trim();
        loc.LocationType = req.LocationType;
        loc.Address = req.Address.Trim();
        loc.IsStore = req.IsStore;
        loc.IsActive = req.IsActive;
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(loc.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Location.Updated", "Location", loc.Id.ToString(), $"Name={loc.Name},Active={loc.IsActive}", ct: ct);
        return Ok(loc);
    }

    [HttpDelete("locations/{id:long}")]
    [RequirePermission(PermissionNames.OrgManage)]
    public async Task<IActionResult> DeleteLocation(long id, CancellationToken ct)
    {
        var loc = await db.Locations.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (loc is null)
        {
            return NotFound(new ProblemDetails { Title = "Location not found.", Status = 404 });
        }
        if (tenantContext.ScopedUnitIds.Count > 0 && !tenantContext.ScopedUnitIds.Contains(loc.OrgUnitId))
        {
            return Forbid();
        }

        loc.IsDeleted = true;
        loc.IsActive = false;
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(loc.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Location.Deleted", "Location", loc.Id.ToString(), $"Name={loc.Name}", ct: ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private bool IsUnitInScope(OrgUnit unit) =>
        tenantContext.IsPlatformAdmin ||
        string.IsNullOrWhiteSpace(tenantContext.ActiveOrgUnitPath) ||
        unit.Path.StartsWith(tenantContext.ActiveOrgUnitPath, StringComparison.Ordinal);

    private async Task RepathSubtreeAsync(OrgUnit unit, string newParentPath, int newDepth, CancellationToken ct)
    {
        var oldPath = unit.Path;
        var newPath = $"{newParentPath}{unit.Id}/";
        var descendants = await db.OrgUnits
            .Where(u => u.Id != unit.Id && u.Path.StartsWith(oldPath))
            .ToListAsync(ct);

        unit.Path = newPath;
        unit.Depth = newDepth;

        foreach (var child in descendants)
        {
            child.Path = newPath + child.Path[oldPath.Length..];
            child.Depth = child.Path.Split('/', StringSplitOptions.RemoveEmptyEntries).Length - 1;
        }
    }
}

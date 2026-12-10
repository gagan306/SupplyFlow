using System.Reflection;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Entities;
using SupplyFlow.BuildingBlocks.Domain.Modules;
using SupplyFlow.BuildingBlocks.Domain.Security;

namespace SupplyFlow.UnitTests;

public class ArchitectureAndSecurityTests
{
    [Fact]
    public void BuildingBlocks_Domain_Must_Have_Zero_Framework_Or_Module_Dependencies()
    {
        var domainAsm = typeof(BaseEntity).Assembly;
        var referencedNames = domainAsm.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert.DoesNotContain(referencedNames, n => n.Contains("EntityFrameworkCore", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedNames, n => n.Contains("AspNetCore", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedNames, n => n.StartsWith("SupplyFlow.Modules", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void BuildingBlocks_Application_Must_Only_Reference_Domain_And_System()
    {
        var appAsm = typeof(ITenantContext).Assembly;
        var referencedNames = appAsm.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert.All(referencedNames, n =>
            Assert.True(n.StartsWith("System", StringComparison.Ordinal) || n == "SupplyFlow.BuildingBlocks.Domain",
                $"Unexpected dependency in Application layer: {n}"));
    }

    [Fact]
    public void All_Ten_Modules_Must_Never_Reference_Sibling_Modules()
    {
        var moduleNames = ModuleIds.All.Select(m => m == ModuleIds.Requests ? "SupplyFlow.Modules.Requests" : $"SupplyFlow.Modules.{m}").ToList();
        var binDir = Path.GetDirectoryName(typeof(ArchitectureAndSecurityTests).Assembly.Location)!;

        foreach (var modName in moduleNames)
        {
            var dllPath = Path.Combine(binDir, $"{modName}.dll");
            if (!File.Exists(dllPath)) continue;

            var asm = Assembly.LoadFrom(dllPath);
            var refs = asm.GetReferencedAssemblies().Select(r => r.Name!).ToList();
            var siblingRefs = refs.Where(r => r.StartsWith("SupplyFlow.Modules.", StringComparison.OrdinalIgnoreCase) && !string.Equals(r, modName, StringComparison.OrdinalIgnoreCase)).ToList();

            Assert.Empty(siblingRefs);
        }
    }

    [Fact]
    public void Staff_Role_Cannot_Approve_Requests_Or_Manage_Organizations()
    {
        var perms = PermissionNames.GetPermissionsForRoles([RoleNames.Staff]);

        Assert.DoesNotContain(PermissionNames.RequestsApprove, perms);
        Assert.DoesNotContain(PermissionNames.OrgManage, perms);
        Assert.DoesNotContain(PermissionNames.StockWrite, perms);
        Assert.DoesNotContain(PermissionNames.PlatformAdmin, perms);
        Assert.Contains(PermissionNames.LoansReadSelf, perms);
        Assert.Contains(PermissionNames.RequestsCreate, perms);
    }

    [Fact]
    public void StoreKeeper_Cannot_Approve_Supply_Requests()
    {
        var perms = PermissionNames.GetPermissionsForRoles([RoleNames.StoreKeeper]);

        Assert.DoesNotContain(PermissionNames.RequestsApprove, perms);
        Assert.Contains(PermissionNames.StockWrite, perms);
        Assert.Contains(PermissionNames.LoansCheckout, perms);
        Assert.Contains(PermissionNames.RequestsDispatch, perms);
    }
}

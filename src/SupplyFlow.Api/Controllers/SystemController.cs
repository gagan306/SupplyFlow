using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Domain.Modules;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/system")]
public sealed class SystemController(IOptionsSnapshot<ModuleOptions> moduleOptions) : ControllerBase
{
    [HttpGet("info")]
    [AllowAnonymous]
    public IActionResult GetInfo()
    {
        var flags = moduleOptions.Value;
        var modules = ModuleIds.All.Select(m => new
        {
            Name = m,
            Enabled = flags.IsEnabled(m)
        });

        return Ok(new
        {
            Application = "SupplyFlow — Multi-Branch Supply & Asset Management",
            Version = "1.0.0",
            Architecture = "Clean Architecture Modular Monolith (10 isolated module schemas)",
            Runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            Modules = modules
        });
    }
}

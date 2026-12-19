using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tenvora.Api.Common;
using Tenvora.Api.Services;

namespace Tenvora.Api.Controllers;

[ApiController, Route("api/reports"), Authorize]
public sealed class ReportsController(IBusinessService service) : ControllerBase
{
    [HttpGet("debt-aging")]
    public async Task<IActionResult> GetDebtAging() =>
        (await service.GetDebtAgingReportAsync(User.GetTenantId())).ToActionResult();
}

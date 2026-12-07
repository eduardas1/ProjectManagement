using MediatR;
using Microsoft.AspNetCore.Mvc;
using ProjectManagement.Application.Common;
using ProjectManagement.Application.Search;
using ProjectManagement.Web.Models;

namespace ProjectManagement.Web.Controllers;

public class SearchController(ISender sender) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Records(int projectId, ProjectSearchScope scope, string? expression, int page = 1,
        CancellationToken cancellationToken = default)
    {
        if (scope == ProjectSearchScope.WorkItems) return RedirectToAction(nameof(Index), new { projectId });
        var options = await sender.Send(new GetWorkSearchOptionsQuery(projectId), cancellationToken);
        if (options == null) return NotFound();
        if (!ModelState.IsValid || !Enum.IsDefined(scope)) return BadRequest();
        var result = await sender.Send(new SearchProjectRecordsQuery(projectId, scope, expression ?? "", page), cancellationToken);
        if (result.Status == OperationStatus.NotFound) return NotFound();
        return View(new RecordSearchViewModel(options, scope, expression ?? "", result.Value, result.Error));
    }

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] int projectId, [FromQuery] WorkSearchViewModel model, CancellationToken cancellationToken)
    {
        var options = await sender.Send(new GetWorkSearchOptionsQuery(projectId), cancellationToken);
        if (options == null) return NotFound();
        model.Options = options;
        model.Input ??= new WorkSearchInput();
        if (ModelState.IsValid)
        {
            var result = await sender.Send(new SearchWorkItemsQuery(projectId, model.Input), cancellationToken);
            if (result.Status == OperationStatus.NotFound) return NotFound();
            if (result.Status == OperationStatus.Success) model.Results = result.Value;
            else ModelState.AddModelError(string.IsNullOrEmpty(result.Field) ? "" : "Input." + result.Field, result.Error!);
        }
        if (!ModelState.IsValid) Response.StatusCode = StatusCodes.Status400BadRequest;
        return View(model);
    }
}

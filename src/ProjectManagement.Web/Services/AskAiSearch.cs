using System.Globalization;
using System.Text.Json;
using MediatR;
using ProjectManagement.Application.Common;
using ProjectManagement.Application.Search;

namespace ProjectManagement.Web.Services;

public class AskAiSearch(ISender sender)
{
    public async Task<AskAiToolResult> SearchAsync(int projectId, string projectKey, AskAiSearchArguments arguments, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ProjectSearchScope>(arguments.Scope, false, out var scope)
            || !Enum.IsDefined(scope) || scope.ToString() != arguments.Scope)
            return new(new { error = "Unknown search scope." }, []);
        var expression = arguments.Expression ?? "";
        var page = arguments.Page ?? 1;
        if (expression.Length > 2000 || page is < 1 or > 100)
            return new(new { error = "Use up to 2000 characters and a page from 1 to 100." }, []);
        const int pageSize = 10;

        if (scope == ProjectSearchScope.WorkItems)
        {
            var input = new WorkSearchInput { Expression = expression, Page = page, PageSize = pageSize,
                Ordering = arguments.Ordering };
            var result = await sender.Send(new SearchWorkItemsQuery(projectId, input), cancellationToken);
            if (result.Status != OperationStatus.Success || result.Value is not { } found)
                return new(new { error = result.Error ?? "Project unavailable." }, []);
            var rows = found.Items.Select(row => new
            {
                row.Number, row.Title, key = $"{found.Project.Key}-{row.Number}",
                type = row.Type.ToString(), status = row.Status.ToString(),
                priority = row.Priority.ToString(), assignee = row.Assignee is { } member
                    ? (member.FirstName + " " + member.LastName).Trim() : null,
                row.DueDate, source = WorkReference(projectId, row.Id)
            }).ToArray();
            return new(new { found.Total, found.Page, found.PageCount, rows },
                rows.Select(row => new AskAiLink($"{row.key} {row.Title}", row.source, Citation: row.key))
                    .Prepend(SearchLink(projectId, scope, found.Expression, found.Page, found.Ordering)).ToArray());
        }

        if (!string.IsNullOrEmpty(arguments.Ordering))
            return new(new { error = "The selected scope is sorted by latest date." }, []);
        var related = await sender.Send(new SearchProjectRecordsQuery(projectId, scope, expression, page, pageSize), cancellationToken);
        if (related.Status != OperationStatus.Success || related.Value is not { } records)
            return new(new { error = related.Error ?? "Project unavailable." }, []);

        var matches = records.Matches.Select(row => new
        {
            row.Id, row.Number, row.Title, text = row.Text,
            key = row.Number is { } number ? $"{projectKey}-{number}" : null,
            row.AuthorId, row.DateUtc, fromStatus = row.FromStatus?.ToString(), toStatus = row.ToStatus?.ToString(),
            source = row.WorkId is { } workId ? WorkReference(projectId, workId)
                : $"/Documents/Details/{row.Id}?projectId={projectId}"
        }).ToArray();
        return new(new { records.Total, records.Page, pageCount = Math.Max(1L, (records.Total + (long)pageSize - 1) / pageSize), rows = matches },
            matches.Select(row => new AskAiLink(row.Title, row.source, Citation: row.key ?? row.Title))
                .Prepend(SearchLink(projectId, scope, records.Expression, records.Page, null)).ToArray());
    }

    private static AskAiLink SearchLink(int projectId, ProjectSearchScope scope, string expression, int page, string? ordering)
    {
        Dictionary<string, string?> values = new()
        {
            ["projectId"] = projectId.ToString(CultureInfo.InvariantCulture)
        };
        if (scope == ProjectSearchScope.WorkItems)
        {
            values["Input.Expression"] = expression;
            values["Input.Page"] = page.ToString(CultureInfo.InvariantCulture);
            values["Input.PageSize"] = "10";
            values["Input.Ordering"] = ordering;
            return new("Open in Search", "/Search" + QueryString.Create(values), true);
        }
        values["scope"] = scope.ToString();
        values["expression"] = expression;
        values["page"] = page.ToString(CultureInfo.InvariantCulture);
        return new("Open in Search", "/Search/Records" + QueryString.Create(values), true);
    }

    private static string WorkReference(int projectId, int id) => $"/WorkItems/Details/{id}?projectId={projectId}";
}

public record AskAiSearchArguments(string Scope, string? Expression, int? Page, string? Ordering);
public record AskAiLink(string Label, string Url, bool IsSearch = false, string? Citation = null);
public record AskAiToolResult(object Data, IReadOnlyList<AskAiLink> Links);

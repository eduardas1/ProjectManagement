using Gridify;
using Microsoft.EntityFrameworkCore;
using ProjectManagement.Application.Common;
using ProjectManagement.Application.Interfaces;
using ProjectManagement.Application.Search;
using ProjectManagement.Domain.Enums;
using ProjectManagement.Infrastructure.Data;
using ProjectManagement.Infrastructure.Search;

namespace ProjectManagement.Infrastructure.Repositories;

public class ProjectSearchRepository(ApplicationDbContext context, IProjectAccess access,
    ICurrentUser currentUser, WorkSearchSyntax syntax) : IProjectSearchRepository
{
    public async Task<OperationResult<ProjectSearchPage>> SearchAsync(SearchProjectRecordsQuery request, CancellationToken cancellationToken)
    {
        if (await access.GetMemberProjectAsync(request.ProjectId, cancellationToken) == null)
            return OperationResult<ProjectSearchPage>.NotFound();
        if (!Enum.IsDefined(request.Scope) || request.Scope == ProjectSearchScope.WorkItems)
            return Invalid("Select a record type.");
        if (request.Page < 1 || request.PageSize is < 1 or > 100)
            return Invalid("Select a valid page and page size.");

        var expression = request.Expression.Trim();
        var error = syntax.ValidateExpression(expression, WorkSearchGrammar.For(request.Scope));
        if (error != null) return Invalid(error);
        var rows = Query(request.ProjectId, request.Scope);
        if (expression.Length != 0) rows = rows.ApplyFiltering(expression, CreateMapper(request.Scope));
        var total = await rows.CountAsync(cancellationToken);
        var page = Math.Min(request.Page, (int)Math.Max(1L, (total + (long)request.PageSize - 1) / request.PageSize));
        var matches = await rows.OrderByDescending(row => row.DateUtc).ThenByDescending(row => row.Id)
            .Skip((page - 1) * request.PageSize).Take(request.PageSize)
            .Select(row => new ProjectSearchMatch(row.Id, row.WorkId, row.Number, row.Title,
                row.Text.Length <= 1200 ? row.Text : row.Text.Substring(0, 1200),
                row.AuthorId, row.DateUtc, row.FromStatus, row.ToStatus))
            .ToArrayAsync(cancellationToken);
        return OperationResult<ProjectSearchPage>.Success(new(request.Scope, expression, page, request.PageSize, total, matches));
    }

    private IQueryable<SearchRow> Query(int projectId, ProjectSearchScope scope)
    {
        var projects = context.Projects.AsNoTracking().Where(project => project.Id == projectId && !project.IsArchived
            && context.ProjectMembers.Any(member => member.ProjectId == project.Id && member.UserId == currentUser.UserId));
        var work = from item in context.WorkItems.AsNoTracking()
                   join project in projects on item.ProjectId equals project.Id
                   where !item.IsArchived
                   select item;
        if (scope == ProjectSearchScope.Comments)
            return from comment in context.Comments.AsNoTracking()
                   join item in work on new { comment.WorkItemId, comment.ProjectId } equals new { WorkItemId = item.Id, item.ProjectId }
                   where !comment.IsDeleted
                   select new SearchRow
                   {
                       Id = comment.Id, WorkId = item.Id, Number = item.Number, Title = item.Title, Text = comment.Body,
                       AuthorId = comment.AuthorId, Created = comment.CreatedAtUtc, DateUtc = comment.CreatedAtUtc,
                       Type = item.Type, Status = item.Status, Priority = item.Priority, AssigneeId = item.AssigneeId
                   };
        if (scope == ProjectSearchScope.History)
            return from change in context.ChangeEvents.AsNoTracking()
                   join item in work on new { change.WorkItemId, change.ProjectId } equals new { WorkItemId = (int?)item.Id, item.ProjectId }
                   where change.Action == "StatusChanged" && ApplicationDbContext.JsonIsValid(change.DetailsJson)
                   select new SearchRow
                   {
                       Id = change.Id, WorkId = item.Id, Number = item.Number, Title = item.Title, Text = change.Summary,
                       AuthorId = change.ActorId, DateUtc = change.OccurredAtUtc, Type = item.Type, Status = item.Status,
                       Priority = item.Priority, AssigneeId = item.AssigneeId,
                       FromStatus = ApplicationDbContext.JsonIsValid(change.DetailsJson)
                           ? (WorkItemStatus?)ApplicationDbContext.JsonInteger(change.DetailsJson, "$.Previous") : null,
                       ToStatus = ApplicationDbContext.JsonIsValid(change.DetailsJson)
                           ? (WorkItemStatus?)ApplicationDbContext.JsonInteger(change.DetailsJson, "$.Current") : null
                   };
        return from document in context.ProjectDocuments.AsNoTracking()
               join project in projects on document.ProjectId equals project.Id
               where !document.IsArchived
               select new SearchRow
               {
                   Id = document.Id, Title = document.Title, Text = document.Body, AuthorId = document.CreatedById,
                   Created = document.CreatedAtUtc, DateUtc = document.UpdatedAtUtc
               };
    }

    private static GridifyMapper<SearchRow> CreateMapper(ProjectSearchScope scope)
    {
        var mapper = new GridifyMapper<SearchRow>(config =>
        {
            config.CaseSensitive = true;
            config.AllowNullSearch = false;
            config.EntityFrameworkCompatibilityLayer = true;
        });
        mapper.AddMap("title", row => row.Title);
        mapper.AddMap("author", row => row.AuthorId);
        if (scope != ProjectSearchScope.History)
        {
            mapper.AddMap("text", row => row.Text);
            mapper.AddMap("created", row => DateOnly.FromDateTime(row.Created));
        }
        if (scope == ProjectSearchScope.Documents)
        {
            mapper.AddMap("updated", row => DateOnly.FromDateTime(row.DateUtc));
            return mapper;
        }
        if (scope == ProjectSearchScope.History)
        {
            mapper.AddMap("changed", row => DateOnly.FromDateTime(row.DateUtc));
            mapper.AddMap("fromStatus", row => row.FromStatus);
            mapper.AddMap("toStatus", row => row.ToStatus);
        }
        mapper.AddMap("number", row => row.Number);
        mapper.AddMap("type", row => row.Type);
        mapper.AddMap("status", row => row.Status);
        mapper.AddMap("priority", row => row.Priority);
        mapper.AddMap("assignee", row => row.AssigneeId);
        return mapper;
    }

    private static OperationResult<ProjectSearchPage> Invalid(string message)
        => OperationResult<ProjectSearchPage>.Invalid("expression", message);

    private sealed class SearchRow
    {
        public int Id { get; init; }
        public int? WorkId { get; init; }
        public int? Number { get; init; }
        public string Title { get; init; } = "";
        public string Text { get; init; } = "";
        public string AuthorId { get; init; } = "";
        public DateTime Created { get; init; }
        public DateTime DateUtc { get; init; }
        public WorkItemType Type { get; init; }
        public WorkItemStatus Status { get; init; }
        public WorkItemPriority Priority { get; init; }
        public string? AssigneeId { get; init; }
        public WorkItemStatus? FromStatus { get; init; }
        public WorkItemStatus? ToStatus { get; init; }
    }
}

using ProjectManagement.Application.Common;
using ProjectManagement.Application.Projects;
using ProjectManagement.Application.Search;
using ProjectManagement.Domain.Entities;
using ProjectManagement.Domain.Enums;
using ProjectManagement.Infrastructure.Repositories;
using ProjectManagement.Infrastructure.Search;

namespace ProjectManagement.Tests;

public class ProjectRecordSearchTests
{
    [Fact]
    public async Task CombinesCommentAndTransitionConditionsOnOneRecordInTheCurrentProject()
    {
        // Arrange
        await using var database = new ProjectTestDatabase();
        await database.InitializeAsync();
        await using var session = database.Open();
        await using var other = database.Open("other");
        var project = (await session.Create.Handle(new CreateProjectCommand("ONE", "One", ""), default)).Value;
        var foreign = (await other.Create.Handle(new CreateProjectCommand("TWO", "Two", ""), default)).Value;
        var date = new DateTime(2026, 12, 4, 9, 0, 0, DateTimeKind.Utc);
        var work = new WorkItem { ProjectId = project, CreatedById = "owner", Number = 1, Title = "Payment",
            Type = WorkItemType.Bug, Status = WorkItemStatus.InProgress };
        var unrelated = new WorkItem { ProjectId = foreign, CreatedById = "other", Number = 1, Title = "Private" };
        session.Context.ProjectMembers.Add(new ProjectMember { ProjectId = project, UserId = "member", JoinedAtUtc = date });
        session.Context.WorkItems.AddRange(work, unrelated);
        await session.Context.SaveChangesAsync();
        session.Context.Comments.AddRange(
            Comment(work, "owner", "Stripe pending", date),
            Comment(work, "member", "Stripe pending", date.AddDays(-7)),
            Comment(work, "member", "Checking the callback", date),
            Comment(unrelated, "member", "Stripe elsewhere", date));
        var removed = Comment(work, "member", "Stripe removed", date);
        removed.IsDeleted = true;
        removed.Body = "";
        removed.DeletedAtUtc = date;
        removed.DeletedById = "owner";
        removed.ModerationReason = "Duplicate";
        session.Context.Comments.Add(removed);
        session.Context.ChangeEvents.AddRange(
            Transition(work, date, WorkItemStatus.InReview, WorkItemStatus.InProgress),
            Transition(work, date.AddMinutes(1), WorkItemStatus.Todo, WorkItemStatus.InReview),
            Transition(work, date.AddDays(-7), WorkItemStatus.InReview, WorkItemStatus.Todo),
            new ChangeEvent { ProjectId = project, WorkItemId = work.Id, ActorId = "owner",
                OccurredAtUtc = date, Action = "StatusChanged", DetailsJson = "{legacy", Summary = "Invalid event" });
        session.Context.ProjectDocuments.AddRange(
            new ProjectDocument { ProjectId = project, CreatedById = "owner", UpdatedById = "owner",
                Title = "Payment guide", Body = "Stripe and callback", CreatedAtUtc = date, UpdatedAtUtc = date },
            new ProjectDocument { ProjectId = foreign, CreatedById = "other", UpdatedById = "other",
                Title = "Private guide", Body = "Stripe and callback", CreatedAtUtc = date, UpdatedAtUtc = date });
        await session.Context.SaveChangesAsync();
        var repository = new ProjectSearchRepository(session.Context, session.Access, new TestUser("owner"), new WorkSearchSyntax());

        // Act
        var falseCombination = await repository.SearchAsync(new(project, ProjectSearchScope.Comments,
            "author=member,text=*Stripe,created>=2026-12-01"), default);
        var comments = await repository.SearchAsync(new(project, ProjectSearchScope.Comments,
            "author=owner,text=*Stripe,created>=2026-12-01,number=1,status=InProgress"), default);
        var history = await repository.SearchAsync(new(project, ProjectSearchScope.History,
            "fromStatus=InReview,toStatus=InProgress,changed>=2026-12-01,status=InProgress"), default);
        var documents = await repository.SearchAsync(new(project, ProjectSearchScope.Documents, "text=*Stripe,updated=2026-12-04"), default);
        var privateResult = await repository.SearchAsync(new(foreign, ProjectSearchScope.Comments, ""), default);
        var invalid = await repository.SearchAsync(new(project, ProjectSearchScope.Documents, "status=InProgress"), default);

        // Assert
        Assert.Empty(falseCombination.Value!.Matches);
        Assert.Equal("Stripe pending", Assert.Single(comments.Value!.Matches).Text);
        Assert.Equal(WorkItemStatus.InProgress, Assert.Single(history.Value!.Matches).ToStatus);
        Assert.Equal("Payment guide", Assert.Single(documents.Value!.Matches).Title);
        Assert.Equal(OperationStatus.NotFound, privateResult.Status);
        Assert.Equal(OperationStatus.Invalid, invalid.Status);
    }

    private static Comment Comment(WorkItem work, string author, string body, DateTime date) => new()
    {
        ProjectId = work.ProjectId, WorkItemId = work.Id, AuthorId = author, Body = body, CreatedAtUtc = date
    };

    private static ChangeEvent Transition(WorkItem work, DateTime date, WorkItemStatus previous, WorkItemStatus current) => new()
    {
        ProjectId = work.ProjectId, WorkItemId = work.Id, ActorId = "owner", OccurredAtUtc = date,
        Action = "StatusChanged", Summary = $"Status changed from {previous} to {current}.",
        DetailsJson = System.Text.Json.JsonSerializer.Serialize(new { Previous = previous, Current = current })
    };
}

using MediatR;
using ProjectManagement.Application.Common;
using ProjectManagement.Domain.Enums;

namespace ProjectManagement.Application.Search;

public record ProjectSearchMatch(int Id, int? WorkId, int? Number, string Title, string Text, string AuthorId,
    DateTime DateUtc, WorkItemStatus? FromStatus, WorkItemStatus? ToStatus);

public record ProjectSearchPage(ProjectSearchScope Scope, string Expression, int Page, int PageSize,
    int Total, IReadOnlyList<ProjectSearchMatch> Matches);

public record SearchProjectRecordsQuery(int ProjectId, ProjectSearchScope Scope, string Expression, int Page = 1, int PageSize = 20)
    : IRequest<OperationResult<ProjectSearchPage>>;

public interface IProjectSearchRepository
{
    Task<OperationResult<ProjectSearchPage>> SearchAsync(SearchProjectRecordsQuery request, CancellationToken cancellationToken);
}

public class SearchProjectRecordsHandler(IProjectSearchRepository repository)
    : IRequestHandler<SearchProjectRecordsQuery, OperationResult<ProjectSearchPage>>
{
    public Task<OperationResult<ProjectSearchPage>> Handle(SearchProjectRecordsQuery request, CancellationToken cancellationToken)
        => repository.SearchAsync(request, cancellationToken);
}

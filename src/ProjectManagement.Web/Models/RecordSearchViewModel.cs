using ProjectManagement.Application.Search;

namespace ProjectManagement.Web.Models;

public record RecordSearchViewModel(WorkSearchOptions Options, ProjectSearchScope Scope, string Expression,
    ProjectSearchPage? Result, string? Error);

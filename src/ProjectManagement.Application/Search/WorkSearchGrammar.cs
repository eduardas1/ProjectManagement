using ProjectManagement.Domain.Enums;

namespace ProjectManagement.Application.Search;

public record WorkSearchField(string Name, string Kind, IReadOnlyList<string> Operators, IReadOnlyList<string> Values);

public enum ProjectSearchScope { WorkItems, Comments, History, Documents }

public static class WorkSearchGrammar
{
    private static readonly string[] Equality = ["=", "!="];
    private static readonly string[] Numeric = ["=", "!=", "<", "<=", ">", ">="];
    private static readonly string[] Text = ["=", "!=", "=*", "!*", "^", "!^", "$", "!$"];

    public static IReadOnlyList<WorkSearchField> Fields { get; } = [
        new("type", "enum", Equality, Enum.GetNames<WorkItemType>()),
        new("status", "enum", Equality, Enum.GetNames<WorkItemStatus>()),
        new("priority", "enum", Equality, Enum.GetNames<WorkItemPriority>()),
        new("assignee", "account", Equality, []),
        new("label", "label", ["=", "=*", "^", "$"], []),
        new("deadline", "date", Numeric, []),
        new("title", "text", Text, []),
        new("description", "text", Text, []),
        new("number", "number", Numeric, [])
    ];

    private static readonly IReadOnlyList<WorkSearchField> Comments = [
        new("text", "text", Text, []), new("author", "account", Equality, []),
        new("created", "date", Numeric, []), Fields[0], Fields[1], Fields[2], Fields[3], Fields[6], Fields[8]
    ];

    private static readonly IReadOnlyList<WorkSearchField> History = [
        new("fromStatus", "enum", Equality, Enum.GetNames<WorkItemStatus>()),
        new("toStatus", "enum", Equality, Enum.GetNames<WorkItemStatus>()),
        new("author", "account", Equality, []), new("changed", "date", Numeric, []),
        Fields[0], Fields[1], Fields[2], Fields[3], Fields[6], Fields[8]
    ];

    private static readonly IReadOnlyList<WorkSearchField> Documents = [
        Fields[6], new("text", "text", Text, []), new("author", "account", Equality, []),
        new("created", "date", Numeric, []), new("updated", "date", Numeric, [])
    ];

    public static IReadOnlyList<WorkSearchField> For(ProjectSearchScope scope) => scope switch
    {
        ProjectSearchScope.WorkItems => Fields,
        ProjectSearchScope.Comments => Comments,
        ProjectSearchScope.History => History,
        ProjectSearchScope.Documents => Documents,
        _ => throw new ArgumentOutOfRangeException(nameof(scope))
    };
}

namespace ProjectManagement.Web.Services;

public class AskAiAccess(IConfiguration configuration)
{
    public SemaphoreSlim Requests { get; } = new(1, 1);

    public bool CanUse(System.Security.Claims.ClaimsPrincipal user) =>
        user.Identity is { IsAuthenticated: true, Name: { } name }
        && !string.IsNullOrWhiteSpace(configuration["AskAi:ApiKey"])
        && !string.IsNullOrWhiteSpace(configuration["AskAi:Model"])
        && string.Equals(configuration["AskAi:Account"], name, StringComparison.OrdinalIgnoreCase);
}

using System.Security.Claims;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ProjectManagement.Application.Search;
using ProjectManagement.Web.Services;

namespace ProjectManagement.Web.Controllers;

public class AskAiController(ISender sender, AskAiAccess access, AskAiConversation assistant, ILogger<AskAiController> logger)
    : Controller
{
    private static readonly JsonSerializerOptions EventJson = new(JsonSerializerDefaults.Web);

    [HttpPost]
    [EnableRateLimiting("ask-ai")]
    [RequestSizeLimit(16000)]
    public async Task<IActionResult> Run(int projectId, Guid conversationId, string? question, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null || !access.CanUse(User)) return NotFound();
        if (!ModelState.IsValid || conversationId == Guid.Empty || string.IsNullOrWhiteSpace(question)
            || question.Length > 2000) return BadRequest();
        var options = await sender.Send(new GetWorkSearchOptionsQuery(projectId), cancellationToken);
        if (options == null) return NotFound();
        if (!await access.Requests.WaitAsync(0, cancellationToken)) return StatusCode(429);

        try
        {
            Response.ContentType = "application/x-ndjson; charset=utf-8";
            Response.Headers.CacheControl = "private, no-store";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(50));
            await assistant.RunAsync(userId, conversationId, options, question.Trim(), Emit, timeout.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (AskAiToolLimitException exception)
        {
            await Emit("error", new { text = $"Search limit reached. The model requested {exception.Requested} searches with {exception.Remaining} available. Try a narrower question." });
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or InvalidDataException
            or OperationCanceledException or InvalidOperationException)
        {
            logger.LogWarning("Ask AI failed with {FailureType}.", exception.GetType().Name);
            await Emit("error", new { text = "Could not finish the request. Try again." });
        }
        finally
        {
            access.Requests.Release();
        }
        return new EmptyResult();

        async Task Emit(string type, object data)
        {
            await Response.WriteAsync(JsonSerializer.Serialize(new { type, data }, EventJson) + "\n", cancellationToken);
            await Response.Body.FlushAsync(cancellationToken);
        }
    }
}

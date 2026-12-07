using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace ProjectManagement.Web.Services;

public class OpenRouterChat(HttpClient client, IConfiguration configuration)
{
    public async Task<JsonObject> SendAsync(JsonObject request, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", configuration["AskAi:ApiKey"]);
        message.Content = JsonContent.Create(request);
        using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("Model request failed.", null, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken);
        if (result?["choices"] is not JsonArray { Count: > 0 } choices
            || choices[0]?["message"] is not JsonObject assistant || result["error"] is not null)
            throw new InvalidDataException("Invalid model response.");
        return result;
    }
}

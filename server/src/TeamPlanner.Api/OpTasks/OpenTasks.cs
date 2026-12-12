using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace TeamPlanner.Api.OpTasks;

/// <summary>Where the key API of OpTasks is (configuration section <c>OpTasks</c>).</summary>
public sealed class OpTasksOptions
{
    public const string Section = "OpTasks";

    /// <summary>Address of OpTasks, e.g. https://optasks.durr.com.br. Empty: open OpTasks tasks are not shown.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>A key of the OpTasks key API with the scope "people" (OpTasks: Admin &gt; API keys). From Key Vault.</summary>
    public string? ApiKey { get; set; }
}

/// <summary>An open OpTasks task of the signed-in person, as the key API gives it.</summary>
public sealed record OpTasksTask(string Id, string Number, string Subject, DateOnly? Deadline, bool Overdue, string Status, string? ProjectNumber, string Link);

/// <summary>
/// The person's open OpTasks tasks, read through the key API of OpTasks (its docs/api.md,
/// <c>POST /api/v1/people/task-counts</c>). They are shown next to the planning tasks and never
/// changed (Franz, 2026-12-02); the link opens them in OpTasks with the person's own rights.
/// Without a configured key, or when OpTasks does not answer, the list is empty.
/// </summary>
public sealed class OpenTasksClient(HttpClient http, IOptions<OpTasksOptions> options, ILogger<OpenTasksClient> log)
{
    private sealed record CountsAnswer(List<OpTasksTask>? TaskList);

    public async Task<IReadOnlyList<OpTasksTask>> OfAsync(string email, CancellationToken ct)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.BaseUrl) || string.IsNullOrWhiteSpace(o.ApiKey) || string.IsNullOrWhiteSpace(email)) return [];
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(o.BaseUrl), "/api/v1/people/task-counts"))
            {
                Content = JsonContent.Create(new { email }),
            };
            request.Headers.Add("X-Api-Key", o.ApiKey);
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return [];
            return (await response.Content.ReadFromJsonAsync<CountsAnswer>(ct))?.TaskList ?? [];
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            log.LogWarning(e, "The open OpTasks tasks could not be read.");
            return [];
        }
    }
}

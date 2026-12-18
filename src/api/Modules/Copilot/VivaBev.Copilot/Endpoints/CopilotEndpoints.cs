using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using VivaBev.Copilot.Application;
using VivaBev.Copilot.Models;
using VivaBev.Identity.Contracts;
using VivaBev.SharedKernel.Abstractions;
using VivaBev.SharedKernel.Security;

namespace VivaBev.Copilot.Endpoints;

internal static class CopilotEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/copilot").WithTags("Copilot").RequireAuthorization(Permissions.Copilot.Use);

        // Whether Copilot can answer at all, so the page can explain setup instead of failing
        group.MapGet("/status", (ModelRouter router) =>
            new CopilotStatusDto(router.Providers.Count > 0, router.Providers.Select(p => p.Name).ToList()));

        // Ask a question, in a new conversation or an existing one of yours; the answered pair is saved to it
        group.MapPost("/ask", async (AskQuestionRequest request, ClaimsPrincipal principal, ICurrentUser currentUser,
            IUserDirectory users, ConversationService conversations, HttpContext http, CancellationToken ct) =>
        {
            var me = await users.GetUserAsync(currentUser.UserId!.Value, ct);
            if (me is null)
                return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Your account was not found.");
            var viewer = new Viewer(me.Id, me.DepartmentId, principal.GetPermissions());

            try
            {
                return Results.Ok(await conversations.AskAsync(viewer, me.DisplayName, request, ct));
            }
            catch (CopilotNotConfiguredException)
            {
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Copilot isn't set up yet",
                    detail: "Add a Gemini or Groq API key to the API's user-secrets, then restart it.");
            }
            catch (CopilotBusyException e)
            {
                http.Response.Headers.RetryAfter = ((int)Math.Ceiling(e.RetryAfter.TotalSeconds)).ToString();
                return Results.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "That's a lot of questions",
                    detail: $"Copilot takes a short break to stay within its free quota. Try again in about {Math.Max(1, (int)Math.Ceiling(e.RetryAfter.TotalMinutes))} minute(s).");
            }
            catch (AllProvidersFailedException e)
            {
                var reasons = string.Join(", ", e.Failures.Select(f => $"{f.Provider} {f.Plain}"));
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Copilot couldn't get an answer",
                    detail: $"No model answered ({reasons}). Try again in a minute.");
            }
        });

        // ---------- your conversation history ----------

        group.MapGet("/conversations", async (ICurrentUser currentUser, ConversationService conversations,
            CancellationToken ct) => await conversations.ListAsync(currentUser.UserId!.Value, ct));

        group.MapGet("/conversations/{id:guid}", async (Guid id, ICurrentUser currentUser,
            ConversationService conversations, CancellationToken ct) =>
            await conversations.GetAsync(currentUser.UserId!.Value, id, ct));

        group.MapPut("/conversations/{id:guid}/title", async (Guid id, RenameConversationRequest request,
            ICurrentUser currentUser, ConversationService conversations, CancellationToken ct) =>
        {
            await conversations.RenameAsync(currentUser.UserId!.Value, id, request.Title, ct);
            return Results.NoContent();
        });

        group.MapDelete("/conversations/{id:guid}", async (Guid id, ICurrentUser currentUser,
            ConversationService conversations, CancellationToken ct) =>
        {
            await conversations.DeleteAsync(currentUser.UserId!.Value, id, ct);
            return Results.NoContent();
        });
    }
}

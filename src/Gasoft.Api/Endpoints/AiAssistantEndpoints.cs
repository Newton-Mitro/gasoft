using Gasoft.Api.Middleware;
using Gasoft.Application.Abstractions;
using Gasoft.Application.Assistant;
using Microsoft.AspNetCore.Mvc;

namespace Gasoft.Api.Endpoints;

public static class AiAssistantEndpoints
{
    private const int MaximumMessages = 11;
    private const int MaximumMessageLength = 2000;
    private const int MaximumConversationLength = 10000;

    public static IEndpointRouteBuilder MapAiAssistantEndpoints(this IEndpointRouteBuilder app)
    {
        var companies = app.MapGroup("/api/v1/companies/{companyId:long}/ai-assistant")
            .RequireAuthorization()
            .AddEndpointFilterFactory(RequestShapeValidationEndpointFilter.Create);

        companies.MapGet("/status", async (
            long companyId,
            ICurrentTenant currentTenant,
            IAiAssistantService assistant,
            CancellationToken cancellationToken) =>
        {
            if (!currentTenant.TenantId.HasValue)
                return Results.Unauthorized();
            if (!await assistant.HasCompanyAccessAsync(currentTenant.TenantId.Value, companyId, cancellationToken))
                return Results.NotFound();
            return Results.Ok(new AssistantStatus(assistant.IsAvailable));
        })
        .WithName("GetAiAssistantStatus");

        companies.MapPost("/messages", async (
            long companyId,
            AssistantChatRequest? request,
            ICurrentTenant currentTenant,
            IAiAssistantService assistant,
            CancellationToken cancellationToken) =>
        {
            var validationErrors = ValidateMessages(request?.Messages);
            if (request?.AcknowledgeProviderData != true)
                validationErrors["acknowledgeProviderData"] = ["Acknowledge that your question and limited report summaries will be sent to OpenAI."];
            if (validationErrors.Count > 0)
                return Results.ValidationProblem(validationErrors);
            if (!currentTenant.TenantId.HasValue)
                return Results.Unauthorized();

            try
            {
                var response = await assistant.ReplyAsync(
                    currentTenant.TenantId.Value,
                    companyId,
                    request!.Messages!,
                    cancellationToken);
                return Results.Ok(response);
            }
            catch (AssistantConfigurationException)
            {
                return Results.Problem(
                    title: "AI assistance is not configured",
                    detail: "Ask your administrator to configure the AI provider.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
            catch (AssistantProviderException exception)
            {
                var detail = exception.ProviderStatusCode is { } statusCode
                    ? $"OpenAI returned HTTP {statusCode}" +
                        (exception.ProviderErrorCode is { } errorCode ? $" ({errorCode})" : string.Empty) +
                        ". Please try again shortly."
                    : "Please try again shortly.";
                return Results.Problem(
                    title: "AI assistance is temporarily unavailable",
                    detail: detail,
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
        })
        .WithName("SendAiAssistantMessage")
        .WithMetadata(new RequestSizeLimitAttribute(32_768))
        .RequireRateLimiting("ai-assistant");

        return app;
    }

    private static Dictionary<string, string[]> ValidateMessages(IReadOnlyList<AssistantMessage>? messages)
    {
        var errors = new Dictionary<string, string[]>();
        if (messages is null || messages.Count == 0 || messages.Count > MaximumMessages ||
            messages.Count % 2 == 0)
        {
            errors["messages"] = [$"Provide an odd number of 1 to {MaximumMessages} alternating messages, ending with a user message."];
            return errors;
        }

        var totalLength = 0;
        for (var index = 0; index < messages.Count; index++)
        {
            var expectedRole = index % 2 == 0 ? "user" : "assistant";
            var message = messages[index];
            if (message is null)
            {
                errors["messages"] = ["Messages cannot contain null entries."];
                continue;
            }
            if (!string.Equals(message.Role, expectedRole, StringComparison.Ordinal))
                errors["messages"] = ["Messages must alternate between user and assistant; system messages are not accepted."];
            if (string.IsNullOrWhiteSpace(message.Content) || message.Content.Length > MaximumMessageLength)
                errors["messages"] = [$"Each message must contain 1 to {MaximumMessageLength} characters."];
            totalLength += message.Content?.Length ?? 0;
        }

        if (totalLength > MaximumConversationLength)
            errors["messages"] = [$"The conversation must not exceed {MaximumConversationLength} characters."];
        return errors;
    }
}

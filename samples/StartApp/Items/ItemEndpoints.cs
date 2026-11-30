using Base.Core;
using Base.Web;
using Base.Web.Auth;

namespace StartApp.Items;

public sealed record ItemRequest(string? Title, string? Note, bool? Done);
public sealed record AskRequest(string? Question);
public sealed record AskResponse(string Answer);

/// <summary>
/// The API of the list. The pattern of every endpoint: who asks (<c>ctx.Person()</c>, the guard has checked the session), check the input
/// with a <see cref="Validator"/>, call the store, answer with the value or an <see cref="Error"/>.
/// </summary>
internal static class ItemEndpoints
{
    public const int MaxTitle = 200, MaxNote = 4000, MaxQuestion = 500;

    public static void MapItems(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/items", async (int? limit, string? cursor, string? q, bool? open, HttpContext ctx, ItemStore items) =>
            await items.ListAsync(ctx.Person().UserId, PageRequest.From(limit, cursor), q is { Length: <= 100 } ? q.Trim() : null, open ?? false, ctx.RequestAborted));

        app.MapGet("/api/items/{id:guid}", async (Guid id, HttpContext ctx, ItemStore items) =>
            await items.FindAsync(ctx.Person().UserId, id, ctx.RequestAborted) is { } item ? Results.Ok(item) : Error.NotFound().ToHttp());

        app.MapPost("/api/items", async (ItemRequest body, HttpContext ctx, ItemStore items) =>
        {
            var v = new Validator();
            var title = v.Text("title", body.Title, MaxTitle);
            var note = v.OptionalText("note", body.Note, MaxNote, multiline: true);
            if (v.Error is { } error) return error.ToHttp();
            return Results.Ok(await items.CreateAsync(ctx.Person().UserId, title, note, ctx.RequestAborted));
        });

        app.MapPut("/api/items/{id:guid}", async (Guid id, ItemRequest body, HttpContext ctx, ItemStore items) =>
        {
            var v = new Validator();
            var title = v.Text("title", body.Title, MaxTitle);
            var note = v.OptionalText("note", body.Note, MaxNote, multiline: true);
            if (v.Error is { } error) return error.ToHttp();
            return await items.UpdateAsync(ctx.Person().UserId, id, title, note, body.Done ?? false, ctx.RequestAborted) is { } item ? Results.Ok(item) : Error.NotFound().ToHttp();
        });

        app.MapDelete("/api/items/{id:guid}", async (Guid id, HttpContext ctx, ItemStore items) =>
            await items.DeleteAsync(ctx.Person().UserId, id, ctx.RequestAborted) ? Results.NoContent() : Error.NotFound().ToHttp());

        // the AI through the hub, in one line (AI-01): the app builds the prompt and the context, the base does the rest. Without a hub: ai_off.
        app.MapPost("/api/items/ask", async (AskRequest body, HttpContext ctx, ItemStore items, HubAi ai) =>
        {
            var v = new Validator();
            var question = v.Text("question", body.Question, MaxQuestion);
            if (v.Error is { } error) return error.ToHttp();
            var open = await items.ListAsync(ctx.Person().UserId, PageRequest.From(30, null), null, true, ctx.RequestAborted);
            const string system = "You help a person with a short list of things to remember. Answer in two or three sentences, in the language of the question.";
            var text = "My open entries:\n" + string.Join("\n", open.Items.Select(i => "- " + i.Title)) + "\n\nQuestion: " + question;
            return (await ai.AskAsync(ctx.Person(), "items.ask", system, text, ctx.RequestAborted, maxTokens: 400)).ToHttp(answer => Results.Ok(new AskResponse(answer)));
        });
    }
}

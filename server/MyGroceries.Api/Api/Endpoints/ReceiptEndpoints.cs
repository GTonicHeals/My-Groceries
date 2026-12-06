using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using MyGroceries.Features.Receipts.Domain;
using MyGroceries.Features.Receipts.Services;
using MyGroceries.Features.Sightings.Services;

namespace MyGroceries.Api;

public static partial class ApiEndpoints
{
    private static void MapReceipts(RouteGroupBuilder api)
    {
        var receipts = api.MapGroup("/receipts");

        receipts.MapGet("/availability", (ReceiptService service) => Results.Ok(new ReceiptAvailabilityResponse(service.IsAvailable)));

        receipts.MapGet("", async (ClaimsPrincipal principal, ReceiptService service, CancellationToken ct) =>
            Results.Ok((await service.ListAsync(AccountId(principal), ct)).Select(ReceiptResponse.From)));

        receipts.MapGet("/{id:int}", async (int id, ClaimsPrincipal principal, ReceiptService service, CancellationToken ct) =>
            await service.GetAsync(AccountId(principal), id, ct) is { } receipt
                ? Results.Ok(ReceiptResponse.From(receipt))
                : Results.NotFound());

        // A multipart form: "photo" (the image) and an optional "proposedStoreId" (picked from GPS on the phone; the
        // position itself is never sent). The form is read here rather than bound, so the group's antiforgery
        // header check is the only one. 201 Queued; 400 for a refused photo, 409 when reading is off, 429 past the
        // daily limit.
        receipts.MapPost("", (HttpRequest request, ClaimsPrincipal principal, ReceiptService service, CancellationToken ct) =>
            Receipting(async () =>
            {
                service.EnsureAvailable();
                if (request.ContentLength > ReceiptService.MaxPhotoBytes + MultipartAllowance)
                    throw new ReceiptException("The photo is larger than 15 MB. Take it again, or choose a smaller one.");
                if (!request.HasFormContentType) throw new ReceiptException("Choose a photo of the receipt.");
                var form = await request.ReadFormAsync(ct);
                var photo = form.Files.GetFile("photo");
                int? storeId = null;
                if (form.TryGetValue("proposedStoreId", out var storeText) && !string.IsNullOrWhiteSpace(storeText))
                    storeId = int.TryParse(storeText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
                        ? parsed
                        : throw new ReceiptException("The proposed Store is not one of your Stores.");
                await using var stream = photo?.OpenReadStream();
                var receipt = await service.UploadAsync(AccountId(principal), stream, photo?.Length ?? 0, storeId, ct);
                return Results.Created($"/api/receipts/{receipt.Id}", ReceiptResponse.From(receipt));
            }))
            .WithMetadata(new RequestSizeLimitAttribute(ReceiptService.MaxPhotoBytes + MultipartAllowance));

        // Owner-only: another account's receipt (or one whose photo is gone) is a 404.
        receipts.MapGet("/{id:int}/photo", async (int id, ClaimsPrincipal principal, ReceiptService service, HttpResponse response, CancellationToken ct) =>
        {
            if (await service.OpenPhotoAsync(AccountId(principal), id, ct) is not { } photo) return Results.NotFound();
            response.Headers.CacheControl = "private, no-store";
            // Served only as the image type its bytes were checked to be.
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.Stream(photo.Photo, photo.Type.ContentType());
        });

        receipts.MapPost("/{id:int}/try-again", (int id, ClaimsPrincipal principal, ReceiptService service, CancellationToken ct) =>
            Receipting(async () =>
                await service.TryAgainAsync(AccountId(principal), id, ct) is { } receipt
                    ? Results.Ok(ReceiptResponse.From(receipt))
                    : Results.NotFound()));

        // 409 for a confirmed receipt (it is a Trip now).
        receipts.MapDelete("/{id:int}", (int id, ClaimsPrincipal principal, ReceiptService service, CancellationToken ct) =>
            Receipting(async () =>
                await service.DeleteAsync(AccountId(principal), id, ct) ? Results.NoContent() : Results.NotFound()));

        // What confirming a read receipt would save, as a starting point: nothing is saved. 409 unless it is Read.
        // ?storeId= auto-matches the lines by that Store's Chain's Receipt names (the proposed Store's by default).
        receipts.MapGet("/{id:int}/proposal", (int id, int? storeId, ClaimsPrincipal principal, ReceiptConfirmationService service, CancellationToken ct) =>
            Receipting(async () =>
                await service.ProposeAsync(AccountId(principal), id, storeId, ct) is { } proposal
                    ? Results.Ok(ReceiptProposalResponse.From(proposal))
                    : Results.NotFound()));

        // One write: 201 with the Trip. 400 (nothing saved) for a confirmation that does not add up; 409 unless the
        // receipt is Read (confirming twice included).
        receipts.MapPost("/{id:int}/confirm", (int id, ConfirmReceiptRequest req, ClaimsPrincipal principal, ReceiptConfirmationService service, CancellationToken ct) =>
            Receipting(async () =>
            {
                try
                {
                    return await service.ConfirmAsync(AccountId(principal), id, req.ToConfirmation(), ct) is { } trip
                        ? Results.Created("/api/trips", TripResponse.From(trip))
                        : Results.NotFound();
                }
                catch (SightingException ex)
                {
                    return BadInput(ex.Message);
                }
            }));
    }

    /// <summary>Room for the multipart form's boundaries and headers around the photo.</summary>
    private const long MultipartAllowance = 64 * 1024;

    /// <summary>Runs a receipt action, answering a refused photo as 400, a refused action as 409 and the daily limit as 429.</summary>
    private static async Task<IResult> Receipting(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (ReceiptException ex)
        {
            return BadInput(ex.Message);
        }
        catch (ReceiptConflictException ex)
        {
            return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
        catch (ReceiptLimitException ex)
        {
            return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status429TooManyRequests);
        }
    }
}

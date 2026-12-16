using Application.DTO.Entries;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ReviewCard = Application.DTO.Entries.Review;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/entries/{entryId}/review"), Tags("Рецензирование")]
public sealed class ReviewsController(IReviewService reviews) : ControllerBase
{
    [HttpGet(Name = "getReview")]
    [EndpointSummary("Открыть рецензию")]
    [EndpointDescription("Назначенный рецензент с начала проверки. Укажите entries[].id из обзора цикла. Для просмотра PDF передайте reviewVersion.id в GET /api/v1/versions/{versionId}/file. До завершения completedAt и noRemarks равны null.")]
    public Task<ReviewCard> Get(Guid entryId, CancellationToken ct) => reviews.GetAsync(entryId, ct);

    [HttpPost("complete", Name = "completeReview")]
    [EndpointSummary("Завершить рецензию без замечаний")]
    [EndpointDescription("Назначенный рецензент до срока рецензирования на этапе review. Передайте expectedVersion из entry.version рецензии. Сервер сохранит noRemarks=true. Повторный запрос вернёт 409.")]
    public Task<ReviewCard> Complete(Guid entryId, CompleteReviewInput input, CancellationToken ct) =>
        reviews.CompleteAsync(entryId, input, ct);
}

using BuildingBlocks.Application.Results;

namespace Organizations.Application.Common;

/// <summary>A 1-based page of a collection. Defaults: page 1, 20 items; at most 100 items per page.</summary>
public sealed record PageRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public static readonly Error Invalid = Error.Validation("Paging.Invalid", $"Page must be at least 1 and page size between 1 and {MaxPageSize}.");

    private PageRequest(int page, int pageSize)
    {
        Page = page;
        PageSize = pageSize;
    }

    public int Page { get; }

    public int PageSize { get; }

    public int Skip => (Page - 1) * PageSize;

    public static Result<PageRequest> Create(int? page, int? pageSize) => Create(page, pageSize, MaxPageSize);

    /// <summary>
    /// A page for a listing with a lower cap than <see cref="MaxPageSize"/> (for example a directory search). Failures keep
    /// the <c>Paging.Invalid</c> code, with the listing's own limit in the message.
    /// </summary>
    public static Result<PageRequest> Create(int? page, int? pageSize, int maxPageSize)
    {
        if (maxPageSize is < DefaultPageSize or > MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(maxPageSize), maxPageSize, $"The cap must be between {DefaultPageSize} and {MaxPageSize}.");
        }

        var p = page ?? 1;
        var size = pageSize ?? DefaultPageSize;
        return p is < 1 or > 100_000 || size < 1 || size > maxPageSize
            ? Result.Failure<PageRequest>(maxPageSize == MaxPageSize ? Invalid : Error.Validation(Invalid.Code, $"Page must be at least 1 and page size between 1 and {maxPageSize}."))
            : Result.Success(new PageRequest(p, size));
    }
}

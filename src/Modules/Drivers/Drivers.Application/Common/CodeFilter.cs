using BuildingBlocks.Application.Results;
using Drivers.Domain.Common;

namespace Drivers.Application.Common;

/// <summary>Parses optional code filters of collection endpoints.</summary>
internal static class CodeFilter
{
    /// <summary>Null when <paramref name="code"/> is empty; the parsed value; or <paramref name="invalid"/>.</summary>
    public static Result<TEnum?> Parse<TEnum>(string? code, Error invalid)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return Result.Success<TEnum?>(null);
        }

        return EnumCode.TryParse<TEnum>(code, out var value) ? Result.Success<TEnum?>(value) : Result.Failure<TEnum?>(invalid);
    }
}

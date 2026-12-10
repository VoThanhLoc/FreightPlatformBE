using BuildingBlocks.Domain;

namespace Vehicles.Domain.Common;

/// <summary>Mandatory free-text reasons (rejections, terminations).</summary>
internal static class Reason
{
    public static string Require(string? reason, int maxLength, string code)
    {
        var normalized = Text.CollapseWhitespace(reason);
        if (normalized is null || normalized.Length > maxLength || normalized.Any(char.IsControl))
        {
            throw new DomainException(code, $"A reason of at most {maxLength} characters is required.");
        }

        return normalized;
    }
}

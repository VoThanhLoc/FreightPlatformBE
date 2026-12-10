using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organizations.Domain.Common;

namespace Organizations.Infrastructure.Persistence.Configurations;

/// <summary>Stores enums as their stable UPPER_SNAKE code (the same code the API uses), never as numbers.</summary>
internal static class EnumCodeConversion
{
    public const int MaxLength = 40;

    public static PropertyBuilder<TEnum> HasEnumCode<TEnum>(this PropertyBuilder<TEnum> property)
        where TEnum : struct, Enum =>
        property
            .HasConversion(value => EnumCode.ToCode(value), code => EnumCode.Parse<TEnum>(code))
            .HasMaxLength(MaxLength)
            .IsUnicode(false)
            .IsRequired();
}

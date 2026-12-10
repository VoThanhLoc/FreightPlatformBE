using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Vehicles.Domain.Common;

namespace Vehicles.Infrastructure.Persistence.Configurations;

/// <summary>Stores enums as their stable UPPER_SNAKE code (the same code the API uses), never as numbers.</summary>
internal static class EnumCodeConversion
{
    public const int MaxLength = 40;

    public static PropertyBuilder<TEnum> HasEnumCode<TEnum>(this PropertyBuilder<TEnum> property)
        where TEnum : struct, Enum =>
        property.HasConversion(Converter<TEnum>()).HasMaxLength(MaxLength).IsUnicode(false).IsRequired();

    public static PropertyBuilder<TEnum?> HasOptionalEnumCode<TEnum>(this PropertyBuilder<TEnum?> property)
        where TEnum : struct, Enum =>
        property.HasConversion(Converter<TEnum>()).HasMaxLength(MaxLength).IsUnicode(false);

    /// <summary>The stored code of <paramref name="value"/>, for index filters and check constraints.</summary>
    public static string Sql<TEnum>(TEnum value)
        where TEnum : struct, Enum => $"'{EnumCode.ToCode(value)}'";

    private static ValueConverter<TEnum, string> Converter<TEnum>()
        where TEnum : struct, Enum =>
        new(value => EnumCode.ToCode(value), code => EnumCode.Parse<TEnum>(code));
}

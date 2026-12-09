using System.Diagnostics.CodeAnalysis;

namespace BuildingBlocks.Application.Results;

/// <summary>
/// Outcome of an application operation that returns no value: either success, or failure with an <see cref="Results.Error"/>.
/// Use results for expected failures; exceptions remain reserved for unexpected ones.
/// </summary>
public class Result
{
    protected Result(Error? error)
    {
        Error = error;
    }

    /// <summary>True when the operation succeeded; <see cref="Error"/> is then <see langword="null"/>.</summary>
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    /// <summary>True when the operation failed; <see cref="Error"/> is then not <see langword="null"/>.</summary>
    [MemberNotNullWhen(true, nameof(Error))]
    public bool IsFailure => Error is not null;

    /// <summary>The failure description, or <see langword="null"/> on success.</summary>
    public Error? Error { get; }

    public static Result Success() => new(null);

    public static Result Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Result(error);
    }

    public static Result<TValue> Success<TValue>(TValue value) => Result<TValue>.Success(value);

    public static Result<TValue> Failure<TValue>(Error error) => Result<TValue>.Failure(error);
}

namespace BuildingBlocks.Application.Results;

/// <summary>
/// Outcome of an application operation that returns a <typeparamref name="TValue"/> on success.
/// Success/failure semantics are inherited from <see cref="Result"/>.
/// </summary>
public sealed class Result<TValue> : Result
{
    private readonly TValue? _value;

    private Result(TValue? value, Error? error)
        : base(error)
    {
        _value = value;
    }

    /// <summary>The value produced by a successful operation.</summary>
    /// <exception cref="InvalidOperationException">Thrown when accessed on a failed result.</exception>
    public TValue Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"Cannot access the value of a failed result. Error: {Error.Code}.");

    public static Result<TValue> Success(TValue value) => new(value, null);

    public static new Result<TValue> Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Result<TValue>(default, error);
    }
}

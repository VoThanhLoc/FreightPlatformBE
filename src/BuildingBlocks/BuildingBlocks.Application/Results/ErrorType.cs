namespace BuildingBlocks.Application.Results;

/// <summary>
/// Category of an expected failure. The API layer maps each category to an HTTP status code in a single place.
/// </summary>
public enum ErrorType
{
    Failure = 0,
    Validation = 1,
    NotFound = 2,
    Conflict = 3,
    Unauthorized = 4,
    Forbidden = 5,
}

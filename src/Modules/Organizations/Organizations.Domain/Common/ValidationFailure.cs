namespace Organizations.Domain.Common;

/// <summary>
/// An invalid input detected by a domain factory's <c>TryCreate</c>. The application layer turns it into a 400 validation
/// error; the message is written for end users.
/// </summary>
public sealed record ValidationFailure(string Code, string Message);

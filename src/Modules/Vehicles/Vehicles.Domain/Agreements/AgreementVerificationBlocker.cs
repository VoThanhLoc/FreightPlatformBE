namespace Vehicles.Domain.Agreements;

/// <summary>
/// Why verifying an operating agreement would be refused right now: the domain error code verification would fail with, and
/// its message for people. A read-only hint (<c>Vehicle.VerificationBlockers</c>); verification itself stays the authority.
/// </summary>
public sealed record AgreementVerificationBlocker(string Code, string Message);

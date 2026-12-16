namespace Vehicles.Application.Verification;

/// <summary>One reason verify would refuse an agreement: the error code verify would return, and its message.</summary>
public sealed record AgreementVerificationBlockerDto(string Code, string Message);

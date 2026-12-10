namespace Vehicles.Domain.Eligibility;

/// <summary>Why a vehicle is not (or not yet) eligible: a stable code for clients, and a message for people.</summary>
public sealed record EligibilityReason(string Code, EligibilityReasonSeverity Severity, string Message);

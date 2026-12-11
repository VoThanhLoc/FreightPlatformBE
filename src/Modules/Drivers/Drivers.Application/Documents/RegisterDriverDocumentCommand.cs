namespace Drivers.Application.Documents;

public sealed record RegisterDriverDocumentCommand(Guid DriverId, string? DocumentType, string? OriginalFileName, string? ContentType, long FileSize, DateOnly? IssuedAt, DateOnly? ExpiresAt);

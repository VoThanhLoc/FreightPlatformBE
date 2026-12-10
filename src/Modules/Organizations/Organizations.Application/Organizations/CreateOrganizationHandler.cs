using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Microsoft.Extensions.Logging;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Audit;
using Organizations.Domain.Organizations;

namespace Organizations.Application.Organizations;

/// <summary>
/// Creates an organization. The organization, its default roles, the creator's OWNER membership and the audit entry are
/// committed in one transaction, so an organization never exists without its initial owner. The creator is the
/// authenticated user, never a user id from the request.
/// </summary>
public sealed partial class CreateOrganizationHandler(
    IOrganizationRepository organizations,
    IOrganizationAuditLog auditLog,
    IOrganizationsUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<CreateOrganizationHandler> logger)
{
    public async Task<Result<OrganizationDto>> HandleAsync(CreateOrganizationCommand command, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Creating an organization requires an authenticated user.");

        var code = Organization.NormalizeCode(command.OrganizationCode);
        if (code is null)
        {
            return Result.Failure<OrganizationDto>(OrganizationErrors.CodeInvalid);
        }

        var details = OrganizationInput.ParseDetails(command.OrganizationName, command.OrganizationType, command.TaxCode, command.Email, command.PhoneNumber);
        if (details.IsFailure)
        {
            return Result.Failure<OrganizationDto>(details.Error);
        }

        if (await organizations.CodeExistsAsync(code, cancellationToken))
        {
            return Result.Failure<OrganizationDto>(OrganizationErrors.CodeAlreadyExists);
        }

        var now = clock.UtcNow;
        var organization = Organization.Create(code, details.Value, userId, now);
        organizations.Add(organization);
        auditLog.Add(OrganizationAuditEntry.Record(organization.Id, userId, OrganizationAuditAction.OrganizationCreated, now, targetResourceId: organization.Id, details: code));

        // A concurrent creation with the same code is caught by the unique index.
        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken), OrganizationErrors.CodeAlreadyExists) is { } error)
        {
            return Result.Failure<OrganizationDto>(error);
        }

        var owner = organization.Members.Single();
        LogCreated(organization.Id, userId);
        return Result.Success(OrganizationDto.From(organization, owner.Id, organization.RoleCodesOf(owner)));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Organization {OrganizationId} created by user {UserId} (initial OWNER)")]
    private partial void LogCreated(Guid organizationId, Guid userId);
}

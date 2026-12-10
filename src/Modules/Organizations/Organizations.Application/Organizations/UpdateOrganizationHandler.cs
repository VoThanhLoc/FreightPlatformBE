using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Audit;
using Organizations.Domain.Roles;

namespace Organizations.Application.Organizations;

/// <summary>Updates the organization profile (ORGANIZATIONS.ORGANIZATION.UPDATE: OWNER, ADMIN). The code cannot change.</summary>
public sealed class UpdateOrganizationHandler(
    IOrganizationRepository organizations,
    IOrganizationAuditLog auditLog,
    IOrganizationsUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
{
    public async Task<Result<OrganizationDto>> HandleAsync(UpdateOrganizationCommand command, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Updating an organization requires an authenticated user.");
        var organization = await organizations.GetAggregateAsync(command.OrganizationId, cancellationToken);
        if (organization is null)
        {
            return Result.Failure<OrganizationDto>(OrganizationErrors.NotFound);
        }

        var actor = AggregateAuthorization.Authorize(organization, userId, OrganizationPermissions.OrganizationUpdate);
        if (actor.IsFailure)
        {
            return Result.Failure<OrganizationDto>(actor.Error);
        }

        var details = OrganizationInput.ParseDetails(command.OrganizationName, command.OrganizationType, command.TaxCode, command.Email, command.PhoneNumber);
        if (details.IsFailure)
        {
            return Result.Failure<OrganizationDto>(details.Error);
        }

        var now = clock.UtcNow;
        organization.UpdateDetails(details.Value, now);
        auditLog.Add(OrganizationAuditEntry.Record(organization.Id, userId, OrganizationAuditAction.OrganizationUpdated, now, targetResourceId: organization.Id));

        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error)
        {
            return Result.Failure<OrganizationDto>(error);
        }

        return Result.Success(OrganizationDto.From(organization, actor.Value.Id, organization.RoleCodesOf(actor.Value)));
    }
}

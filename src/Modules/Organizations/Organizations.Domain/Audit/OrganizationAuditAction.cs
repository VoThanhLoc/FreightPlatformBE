namespace Organizations.Domain.Audit;

/// <summary>Sensitive operations recorded in the organization audit trail.</summary>
public enum OrganizationAuditAction
{
    OrganizationCreated = 1,
    OrganizationUpdated = 2,
    MemberSuspended = 10,
    MemberReactivated = 11,
    MemberRemoved = 12,
    MemberJoined = 13,
    RoleAssigned = 20,
    RoleRemoved = 21,
    OwnershipTransferred = 22,
    InvitationCreated = 30,
    InvitationRevoked = 31,
    InvitationAccepted = 32,
    InvitationRejected = 33,
    DocumentRegistered = 40,
    DocumentArchived = 41,
    AddressAdded = 50,
    AddressUpdated = 51,
    AddressDeleted = 52,
}

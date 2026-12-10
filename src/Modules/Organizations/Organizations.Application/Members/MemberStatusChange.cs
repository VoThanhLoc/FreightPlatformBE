namespace Organizations.Application.Members;

/// <summary>Member status change requested by an authorized member.</summary>
public enum MemberStatusChange
{
    Suspend,
    Reactivate,
    Remove,
}

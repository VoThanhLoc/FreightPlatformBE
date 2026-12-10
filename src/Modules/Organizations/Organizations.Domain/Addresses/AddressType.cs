namespace Organizations.Domain.Addresses;

/// <summary>
/// Purpose of an address. Codes: <c>REGISTERED</c> (legal address, at most one per organization), <c>OFFICE</c>,
/// <c>WAREHOUSE</c>, <c>OTHER</c>.
/// </summary>
public enum AddressType
{
    Registered = 1,
    Office = 2,
    Warehouse = 3,
    Other = 99,
}

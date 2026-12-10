namespace Organizations.Domain.Organizations;

/// <summary>Kind of business. Codes: <c>SHIPPER</c>, <c>TRANSPORT_COMPANY</c>, <c>WAREHOUSE_OPERATOR</c>, <c>OTHER</c>.</summary>
public enum OrganizationType
{
    Shipper = 1,
    TransportCompany = 2,
    WarehouseOperator = 3,
    Other = 99,
}

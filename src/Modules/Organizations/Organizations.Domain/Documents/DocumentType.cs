namespace Organizations.Domain.Documents;

/// <summary>Kind of organization document. Codes: <c>BUSINESS_REGISTRATION</c>, <c>TAX_REGISTRATION</c>, <c>TRANSPORT_LICENSE</c>, <c>INSURANCE_CERTIFICATE</c>, <c>OTHER</c>.</summary>
public enum DocumentType
{
    BusinessRegistration = 1,
    TaxRegistration = 2,
    TransportLicense = 3,
    InsuranceCertificate = 4,
    Other = 99,
}

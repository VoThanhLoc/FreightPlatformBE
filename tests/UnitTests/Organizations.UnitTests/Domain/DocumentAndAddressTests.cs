using BuildingBlocks.Domain;
using Organizations.Domain.Addresses;
using Organizations.Domain.Documents;

namespace Organizations.UnitTests.Domain;

public sealed class DocumentAndAddressTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 11, 0, 0, TimeSpan.Zero);

    private static DocumentFile File(string name = "licence.pdf", string type = "application/pdf", long size = 1024)
    {
        Assert.True(DocumentFile.TryCreate(name, type, size, out var file, out var failure), failure?.Code);
        return file!;
    }

    [Fact]
    public void Registered_document_waits_for_its_file_under_a_server_generated_key()
    {
        var organizationId = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();

        var document = OrganizationDocument.Register(organizationId, DocumentType.TransportLicense, File(), user, Now);

        Assert.Equal(DocumentStatus.PendingUpload, document.Status);
        Assert.Null(document.UploadedAt);
        Assert.Equal(user, document.UploadedByUserId);
        Assert.Equal($"organizations/{organizationId:N}/documents/{document.Id:N}", document.FileStorageKey);
    }

    [Fact]
    public void Document_lifecycle()
    {
        var document = OrganizationDocument.Register(Guid.NewGuid(), DocumentType.BusinessRegistration, File(), Guid.NewGuid(), Now);
        var verifier = Guid.NewGuid();

        Assert.Equal("Document.NotAwaitingVerification", Assert.Throws<DomainException>(() => document.Verify(verifier, Now)).Code);

        document.MarkUploaded(Now);
        Assert.Equal(DocumentStatus.Uploaded, document.Status);
        Assert.Equal("Document.NotPendingUpload", Assert.Throws<DomainException>(() => document.MarkUploaded(Now)).Code);

        document.Reject(verifier, "  Blurry   scan ", Now);
        Assert.Equal(DocumentStatus.Rejected, document.Status);
        Assert.Equal("Blurry scan", document.RejectionReason);
        Assert.Equal(verifier, document.VerifiedByUserId);

        document.Archive(Now);
        Assert.Equal(DocumentStatus.Archived, document.Status);
        Assert.Equal("Document.AlreadyArchived", Assert.Throws<DomainException>(() => document.Archive(Now)).Code);
    }

    [Fact]
    public void Verify_records_the_verifier()
    {
        var document = OrganizationDocument.Register(Guid.NewGuid(), DocumentType.InsuranceCertificate, File(), Guid.NewGuid(), Now);
        document.MarkUploaded(Now);
        var verifier = Guid.NewGuid();

        document.Verify(verifier, Now.AddHours(1));

        Assert.Equal(DocumentStatus.Verified, document.Status);
        Assert.Equal(Now.AddHours(1), document.VerifiedAt);
        Assert.Equal(verifier, document.VerifiedByUserId);
        Assert.Equal("Document.RejectionReasonInvalid", Assert.Throws<DomainException>(() =>
        {
            var other = OrganizationDocument.Register(Guid.NewGuid(), DocumentType.Other, File(), Guid.NewGuid(), Now);
            other.MarkUploaded(Now);
            other.Reject(verifier, "   ", Now);
        }).Code);
    }

    [Theory]
    [InlineData("", "application/pdf", 10, "Document.FileNameInvalid")]
    [InlineData("dir/scan.pdf", "application/pdf", 10, "Document.FileNameInvalid")]
    [InlineData("dir\\scan.pdf", "application/pdf", 10, "Document.FileNameInvalid")]
    [InlineData("..", "application/pdf", 10, "Document.FileNameInvalid")]
    [InlineData("scan.exe", "application/x-msdownload", 10, "Document.ContentTypeNotAllowed")]
    [InlineData("scan.pdf", "application/pdf", 0, "Document.FileSizeInvalid")]
    [InlineData("scan.pdf", "application/pdf", 20 * 1024 * 1024 + 1, "Document.FileSizeInvalid")]
    public void Invalid_files_are_rejected(string name, string type, long size, string code)
    {
        Assert.False(DocumentFile.TryCreate(name, type, size, out _, out var failure));
        Assert.Equal(code, failure!.Code);
    }

    [Fact]
    public void Content_type_is_normalized() => Assert.Equal("image/png", File("logo.png", " IMAGE/PNG ").ContentType);

    private static AddressDetails Address(decimal? latitude = 10.7769m, decimal? longitude = 106.7009m, string country = "vn", string? phone = "+84 28 3822 1234")
    {
        Assert.True(AddressDetails.TryCreate(" Head office ", " 1  Le Duan ", null, "Ben Nghe", "District 1", " Ho Chi Minh City ", "700000", country, "Nguyen Van A", phone, latitude, longitude, out var details, out var failure), failure?.Code);
        return details!;
    }

    [Fact]
    public void Address_is_normalized_with_coordinates_rounded_to_six_decimals()
    {
        var details = Address(10.12345678m, -106.98765432m);

        Assert.Equal("Head office", details.Label);
        Assert.Equal("1 Le Duan", details.AddressLine1);
        Assert.Equal("Ho Chi Minh City", details.City);
        Assert.Equal("VN", details.CountryCode);
        Assert.Equal("+842838221234", details.ContactPhone);
        Assert.Equal(10.123457m, details.Latitude);
        Assert.Equal(-106.987654m, details.Longitude);
    }

    [Fact]
    public void Address_without_coordinates_is_valid() => Assert.Null(Address(null, null).Latitude);

    [Theory]
    [InlineData(10.0, null, "VN", "Address.CoordinatesIncomplete")]
    [InlineData(91.0, 0.0, "VN", "Address.CoordinatesOutOfRange")]
    [InlineData(0.0, 180.5, "VN", "Address.CoordinatesOutOfRange")]
    [InlineData(null, null, "VNM", "Address.CountryCodeInvalid")]
    [InlineData(null, null, "V1", "Address.CountryCodeInvalid")]
    public void Invalid_addresses_are_rejected(double? latitude, double? longitude, string country, string code)
    {
        Assert.False(AddressDetails.TryCreate(null, "1 Le Duan", null, null, null, "HCMC", null, country, null, null, (decimal?)latitude, (decimal?)longitude, out _, out var failure));
        Assert.Equal(code, failure!.Code);
    }

    [Fact]
    public void Address_line_and_city_are_required()
    {
        Assert.False(AddressDetails.TryCreate(null, " ", null, null, null, "HCMC", null, "VN", null, null, null, null, out _, out var line));
        Assert.Equal("Address.LineInvalid", line!.Code);
        Assert.False(AddressDetails.TryCreate(null, "1 Le Duan", null, null, null, null, null, "VN", null, null, null, null, out _, out var city));
        Assert.Equal("Address.CityInvalid", city!.Code);
        Assert.False(AddressDetails.TryCreate(null, "1 Le Duan", null, null, null, "HCMC", null, "VN", null, "12345", null, null, out _, out var phone));
        Assert.Equal("Address.ContactPhoneInvalid", phone!.Code);
    }

    [Fact]
    public void Address_create_and_update()
    {
        var address = OrganizationAddress.Create(Guid.NewGuid(), AddressType.Warehouse, Address(), Now);
        Assert.Equal(AddressType.Warehouse, address.AddressType);

        address.Update(AddressType.Office, Address(null, null), Now.AddDays(1));

        Assert.Equal(AddressType.Office, address.AddressType);
        Assert.Null(address.Latitude);
        Assert.Equal(Now.AddDays(1), address.UpdatedAt);
        Assert.Equal("Address.TypeInvalid", Assert.Throws<DomainException>(() => address.Update((AddressType)7, Address(), Now)).Code);
    }
}

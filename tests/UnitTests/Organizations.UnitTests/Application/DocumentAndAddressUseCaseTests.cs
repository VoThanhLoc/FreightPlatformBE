using Organizations.Application.Addresses;
using Organizations.Application.Common;
using Organizations.Application.Documents;
using Organizations.Domain.Roles;
using Organizations.UnitTests.Support;

namespace Organizations.UnitTests.Application;

public sealed class DocumentAndAddressUseCaseTests
{
    private readonly OrganizationsTestHarness _harness = new();

    private static AddressInput Address(string type = "OFFICE", string city = "Ho Chi Minh City") =>
        new(type, "Head office", "12 Nguyen Hue", null, "Ben Nghe", "District 1", city, "700000", "vn", "Front desk", "+84281234567", 10.7769m, 106.7009m);

    [Fact]
    public async Task An_admin_registers_document_metadata_that_awaits_upload()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var admin = _harness.AddMember(organization, OrganizationRoleCodes.Admin);
        _harness.ActAs(admin.UserId);

        var result = await _harness.RegisterDocument().HandleAsync(new RegisterDocumentCommand(organization.Id, "business_registration", "licence.pdf", "application/pdf", 12_345), CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal("PENDING_UPLOAD", result.Value.Status);
        Assert.Null(result.Value.UploadedAt);
        Assert.Equal(admin.UserId, result.Value.UploadedByUserId);
        Assert.StartsWith($"organizations/{organization.Id:N}/documents/", _harness.Store.Documents.Single().FileStorageKey, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_manager_can_read_documents_but_not_manage_them_and_a_driver_cannot_read_them()
    {
        var (organization, ownerUserId) = await _harness.CreateOrganizationAsync();
        var created = await _harness.RegisterDocument().HandleAsync(new RegisterDocumentCommand(organization.Id, "OTHER", "a.png", "image/png", 10), CancellationToken.None);
        var manager = _harness.AddMember(organization, OrganizationRoleCodes.Manager);
        var driver = _harness.AddMember(organization, OrganizationRoleCodes.Driver);

        _harness.ActAs(manager.UserId);
        Assert.True((await _harness.DocumentQueries().GetAsync(organization.Id, created.Value.Id, CancellationToken.None)).IsSuccess);
        Assert.Equal(OrganizationErrors.Forbidden, (await _harness.ArchiveDocument().HandleAsync(organization.Id, created.Value.Id, CancellationToken.None)).Error);

        _harness.ActAs(driver.UserId);
        Assert.Equal(OrganizationErrors.Forbidden, (await _harness.DocumentQueries().ListAsync(organization.Id, null, null, null, null, CancellationToken.None)).Error);

        _harness.ActAs(ownerUserId);
        Assert.Equal("ARCHIVED", (await _harness.ArchiveDocument().HandleAsync(organization.Id, created.Value.Id, CancellationToken.None)).Value.Status);
    }

    [Theory]
    [InlineData("PASSPORT", "a.pdf", "application/pdf", 10, "Document.TypeInvalid")]
    [InlineData("OTHER", "../a.pdf", "application/pdf", 10, "Document.FileNameInvalid")]
    [InlineData("OTHER", "a.exe", "application/x-msdownload", 10, "Document.ContentTypeNotAllowed")]
    [InlineData("OTHER", "a.pdf", "application/pdf", 0, "Document.FileSizeInvalid")]
    public async Task Document_metadata_is_validated(string type, string name, string contentType, long size, string expected)
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var result = await _harness.RegisterDocument().HandleAsync(new RegisterDocumentCommand(organization.Id, type, name, contentType, size), CancellationToken.None);
        Assert.Equal(expected, result.Error?.Code);
    }

    [Fact]
    public async Task Documents_of_another_organization_are_not_visible()
    {
        var (first, _) = await _harness.CreateOrganizationAsync("FIRST");
        var document = await _harness.RegisterDocument().HandleAsync(new RegisterDocumentCommand(first.Id, "OTHER", "a.pdf", "application/pdf", 10), CancellationToken.None);
        var (second, _) = await _harness.CreateOrganizationAsync("SECOND");

        Assert.Equal(OrganizationErrors.DocumentNotFound, (await _harness.DocumentQueries().GetAsync(second.Id, document.Value.Id, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.NotFound, (await _harness.DocumentQueries().GetAsync(first.Id, document.Value.Id, CancellationToken.None)).Error);
    }

    [Fact]
    public async Task A_manager_adds_updates_and_deletes_addresses()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var manager = _harness.AddMember(organization, OrganizationRoleCodes.Manager);
        _harness.ActAs(manager.UserId);
        var handler = _harness.ManageAddress();

        var added = await handler.AddAsync(organization.Id, Address(), CancellationToken.None);
        Assert.True(added.IsSuccess, added.Error?.Code);
        Assert.Equal("VN", added.Value.CountryCode);

        var updated = await handler.UpdateAsync(organization.Id, added.Value.Id, Address("WAREHOUSE", "Binh Duong"), CancellationToken.None);
        Assert.Equal("WAREHOUSE", updated.Value.AddressType);
        Assert.Equal("Binh Duong", updated.Value.City);

        Assert.True((await handler.DeleteAsync(organization.Id, added.Value.Id, CancellationToken.None)).IsSuccess);
        Assert.Empty(_harness.Store.Addresses);
        Assert.Equal(3, _harness.Store.AuditEntries.Count(e => e.TargetResourceId == added.Value.Id));
    }

    [Fact]
    public async Task An_organization_has_many_addresses_but_one_registered_address()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var handler = _harness.ManageAddress();

        Assert.True((await handler.AddAsync(organization.Id, Address("REGISTERED"), CancellationToken.None)).IsSuccess);
        Assert.True((await handler.AddAsync(organization.Id, Address("WAREHOUSE"), CancellationToken.None)).IsSuccess);
        var office = await handler.AddAsync(organization.Id, Address("OFFICE"), CancellationToken.None);

        Assert.Equal(OrganizationErrors.RegisteredAddressExists, (await handler.AddAsync(organization.Id, Address("REGISTERED"), CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.RegisteredAddressExists, (await handler.UpdateAsync(organization.Id, office.Value.Id, Address("REGISTERED"), CancellationToken.None)).Error);

        var list = await _harness.AddressQueries().ListAsync(organization.Id, null, null, null, CancellationToken.None);
        Assert.Equal(3, list.Value.TotalCount);
        Assert.Single((await _harness.AddressQueries().ListAsync(organization.Id, "warehouse", null, null, CancellationToken.None)).Value.Items);
    }

    [Fact]
    public async Task A_driver_reads_addresses_but_cannot_change_them()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var added = await _harness.ManageAddress().AddAsync(organization.Id, Address(), CancellationToken.None);
        var driver = _harness.AddMember(organization, OrganizationRoleCodes.Driver);
        _harness.ActAs(driver.UserId);

        Assert.True((await _harness.AddressQueries().GetAsync(organization.Id, added.Value.Id, CancellationToken.None)).IsSuccess);
        Assert.Equal(OrganizationErrors.Forbidden, (await _harness.ManageAddress().DeleteAsync(organization.Id, added.Value.Id, CancellationToken.None)).Error);
        Assert.Single(_harness.Store.Addresses);
    }

    [Fact]
    public async Task Address_input_is_validated()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var handler = _harness.ManageAddress();

        Assert.Equal(OrganizationErrors.AddressTypeInvalid, (await handler.AddAsync(organization.Id, Address("HOME"), CancellationToken.None)).Error);
        Assert.Equal("Address.CityInvalid", (await handler.AddAsync(organization.Id, Address(city: " "), CancellationToken.None)).Error?.Code);
        Assert.Equal("Address.CoordinatesIncomplete", (await handler.AddAsync(organization.Id, Address() with { Longitude = null }, CancellationToken.None)).Error?.Code);
    }
}

using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Claims;
using BuildingBlocks.Application.Results;
using BuildingBlocks.Contracts;
using Drivers.Contracts;
using Freight.Api.Authorization;
using Freight.Api.Controllers;
using Freight.Api.Controllers.Lookups;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Vehicles.Contracts;

namespace Freight.Api.UnitTests;

/// <summary>
/// Host side of the party lookups: the context authorizer delegates to the owning module and keeps its verdict, requests
/// need exactly one identifier and one context, and the rate-limit partition is per user.
/// </summary>
public sealed class LookupAuthorizationTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task A_vehicle_context_is_decided_by_Vehicles_only()
    {
        var vehicles = new VehicleStub(ResourceAccessResult.Allowed);
        var drivers = new DriverStub(ResourceAccessResult.Allowed);
        var vehicleId = Guid.CreateVersion7();

        var result = await new LookupContextAuthorizer(vehicles, drivers).AuthorizeAsync(vehicleId, null, None);

        Assert.True(result.IsSuccess);
        Assert.Equal([vehicleId], vehicles.Calls);
        Assert.Empty(drivers.Calls);
    }

    [Fact]
    public async Task An_organization_context_is_decided_by_Drivers_only()
    {
        var vehicles = new VehicleStub(ResourceAccessResult.Allowed);
        var drivers = new DriverStub(ResourceAccessResult.Allowed);
        var organizationId = Guid.CreateVersion7();

        var result = await new LookupContextAuthorizer(vehicles, drivers).AuthorizeAsync(null, organizationId, None);

        Assert.True(result.IsSuccess);
        Assert.Equal([organizationId], drivers.Calls);
        Assert.Empty(vehicles.Calls);
    }

    [Fact]
    public async Task Exactly_one_context_is_required_and_nothing_is_asked_otherwise()
    {
        var vehicles = new VehicleStub(ResourceAccessResult.Allowed);
        var drivers = new DriverStub(ResourceAccessResult.Allowed);
        var authorizer = new LookupContextAuthorizer(vehicles, drivers);

        Assert.Same(LookupContextAuthorizer.ContextInvalid, (await authorizer.AuthorizeAsync(null, null, None)).Error);
        Assert.Same(LookupContextAuthorizer.ContextInvalid, (await authorizer.AuthorizeAsync(Guid.CreateVersion7(), Guid.CreateVersion7(), None)).Error);
        Assert.Empty(vehicles.Calls);
        Assert.Empty(drivers.Calls);
    }

    [Theory]
    [InlineData(ResourceAccessOutcome.NotFound, ErrorType.NotFound, 404)]
    [InlineData(ResourceAccessOutcome.Forbidden, ErrorType.Forbidden, 403)]
    [InlineData(ResourceAccessOutcome.Rejected, ErrorType.Failure, 422)]
    public async Task Denials_keep_the_owning_modules_code_message_and_status(ResourceAccessOutcome outcome, ErrorType expectedType, int expectedStatus)
    {
        var denial = ResourceAccessResult.Denied(outcome, "Vehicle.Code", "Client-safe message.");
        var authorizer = new LookupContextAuthorizer(new VehicleStub(denial), new DriverStub(denial));

        foreach (var result in new[] { await authorizer.AuthorizeAsync(Guid.CreateVersion7(), null, None), await authorizer.AuthorizeAsync(null, Guid.CreateVersion7(), None) })
        {
            Assert.Equal(("Vehicle.Code", "Client-safe message.", expectedType), (result.Error!.Code, result.Error.Message, result.Error.Type));
            Assert.Equal(expectedStatus, ResultHttpMapper.GetStatusCode(result.Error.Type));
        }
    }

    [Theory]
    [InlineData("user@example.com", null, true, false, true)]
    [InlineData(null, "+84901234567", false, true, true)]
    [InlineData(null, null, true, false, false)]
    [InlineData("user@example.com", "+84901234567", true, false, false)]
    [InlineData("user@example.com", null, false, false, false)]
    [InlineData("user@example.com", null, true, true, false)]
    [InlineData("  ", "+84901234567", false, true, true)]
    public void A_user_lookup_request_needs_exactly_one_identifier_and_one_context(string? email, string? phone, bool withVehicle, bool withOrganization, bool valid)
    {
        var request = new UserLookupRequest(email, phone, withVehicle ? Guid.CreateVersion7() : null, withOrganization ? Guid.CreateVersion7() : null);

        Assert.Equal(valid, Validate(request).Count == 0);
    }

    [Fact]
    public void Lookup_endpoints_use_the_lookup_rate_limit_and_no_global_permission_or_anonymous_access()
    {
        foreach (var action in new[] { typeof(UserLookupController).GetMethod(nameof(UserLookupController.Lookup))!, typeof(OrganizationDirectoryController).GetMethod(nameof(OrganizationDirectoryController.Search))! })
        {
            var attributes = action.GetCustomAttributes(inherit: true).Concat(action.DeclaringType!.GetCustomAttributes(inherit: true)).ToList();
            Assert.Equal(RateLimitingExtensions.LookupPolicy, Assert.Single(attributes.OfType<EnableRateLimitingAttribute>()).PolicyName);
            Assert.Empty(attributes.OfType<HasPermissionAttribute>());
            Assert.Empty(attributes.OfType<AuthorizeAttribute>());
            Assert.Empty(attributes.OfType<AllowAnonymousAttribute>());
        }
    }

    [Fact]
    public void The_lookup_partition_is_per_authenticated_user_and_per_ip_for_anonymous_requests()
    {
        var userA = Guid.CreateVersion7();
        var userB = Guid.CreateVersion7();
        var ip = IPAddress.Parse("203.0.113.7");

        var a = RateLimitingExtensions.LookupPartitionKey(Context(userA, ip));
        var aElsewhere = RateLimitingExtensions.LookupPartitionKey(Context(userA, IPAddress.Parse("198.51.100.1")));
        var b = RateLimitingExtensions.LookupPartitionKey(Context(userB, ip));
        var anonymous = RateLimitingExtensions.LookupPartitionKey(Context(null, ip));

        // A "sub" claim on an unauthenticated identity (for example an invalid token) is never trusted.
        var forged = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userA.ToString())])) };
        forged.Connection.RemoteIpAddress = ip;

        Assert.Equal($"user:{userA:N}", a);
        Assert.Equal(a, aElsewhere);
        Assert.NotEqual(a, b);
        Assert.Equal("anonymous:203.0.113.7", anonymous);
        Assert.Equal(anonymous, RateLimitingExtensions.LookupPartitionKey(forged));
        Assert.Equal("anonymous:unknown", RateLimitingExtensions.LookupPartitionKey(new DefaultHttpContext()));
    }

    private static DefaultHttpContext Context(Guid? userId, IPAddress ip)
    {
        var identity = userId is { } id ? new ClaimsIdentity([new Claim("sub", id.ToString())], authenticationType: "Bearer") : new ClaimsIdentity();
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        context.Connection.RemoteIpAddress = ip;
        return context;
    }

    /// <summary>
    /// The cross-field rules only (<see cref="IValidatableObject"/>). Attributes on record constructor parameters
    /// ([Required], [StringLength]) are applied by MVC model validation, which the API integration tests exercise.
    /// </summary>
    private static List<ValidationResult> Validate(IValidatableObject request) =>
        [.. request.Validate(new ValidationContext(request))];

    private sealed class VehicleStub(ResourceAccessResult answer) : IVehicleAgreementAuthorization
    {
        public List<Guid> Calls { get; } = [];

        public Task<ResourceAccessResult> AuthorizeAgreementManagementAsync(Guid vehicleId, CancellationToken cancellationToken)
        {
            Calls.Add(vehicleId);
            return Task.FromResult(answer);
        }
    }

    private sealed class DriverStub(ResourceAccessResult answer) : IDriverAffiliationAuthorization
    {
        public List<Guid> Calls { get; } = [];

        public Task<ResourceAccessResult> AuthorizeAffiliationManagementAsync(Guid organizationId, CancellationToken cancellationToken)
        {
            Calls.Add(organizationId);
            return Task.FromResult(answer);
        }
    }
}

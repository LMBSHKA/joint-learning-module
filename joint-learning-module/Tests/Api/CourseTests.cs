using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Data.Seeding;
using Microsoft.EntityFrameworkCore;
using Models.Entities;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class CourseTests
{
    private static readonly string Assignment = $"/api/v1/assignments/{DemoData.AssignmentId}";

    [Fact]
    public async Task SessionMustBeValidActiveAndNotForged()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        const string url = "/api/v1/me";
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Client.GetAsync(url)).StatusCode);
        api.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Client.GetAsync(url)).StatusCode);

        var expired = await api.SignIn("teacher", expired: true).GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        Assert.Contains("SESSION_EXPIRED", await expired.Content.ReadAsStringAsync());

        await using var db = database.Open();
        await db.Users.Where(u => u.Subject == "demo:mila").ExecuteUpdateAsync(s => s.SetProperty(u => u.Active, false));
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.SignIn("mila").GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.SignIn("unknown").GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task DisabledSessionIsRejectedBeforeLookingUpAnyCycle()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var draft = await client.CreateAsync();
        await using var db = database.Open();
        await db.Users.Where(u => u.Subject == "demo:teacher").ExecuteUpdateAsync(s => s.SetProperty(u => u.Active, false));

        foreach (var id in new[] { draft.Cycle.Id, Guid.NewGuid() })
        foreach (var suffix in new[] { "", "/settings", "/readiness?action=start" })
        {
            var response = await (await client.GetAsync(Workflow.Cycle(id) + suffix))
                .ReadAsync<JsonElement>(HttpStatusCode.Unauthorized);
            Assert.Equal("SESSION_EXPIRED", response.GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task AssignmentVisibilityUsesActiveCourseAndTeamMemberships()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/me");
        Assert.Equal("teacher", me.GetProperty("courses")[0].GetProperty("courseRole").GetString());
        var teacher = await client.GetFromJsonAsync<JsonElement>(Assignment);
        Assert.Equal("03", teacher.GetProperty("assignment").GetProperty("number").GetString());
        Assert.Equal(2, teacher.GetProperty("teams").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, teacher.GetProperty("cycle").ValueKind);
        Assert.Equal("createCycle", teacher.GetProperty("allowedActions")[0].GetString());

        var student = await api.SignIn("oleg").GetFromJsonAsync<JsonElement>(Assignment);
        Assert.Equal("Орбита", Assert.Single(student.GetProperty("teams").EnumerateArray()).GetProperty("name").GetString());
        Assert.Empty(student.GetProperty("allowedActions").EnumerateArray());

        await using var db = database.Open();
        var membership = await db.CourseMemberships.SingleAsync(m => m.User.Subject == "demo:oleg");
        db.CourseMemberships.Add(new CourseMembership
        {
            UserId = membership.UserId, Role = CourseRole.Student,
            Course = new Course { Title = "Другой курс", Term = "Весна", Timezone = "UTC" }
        });
        membership.Status = MembershipStatus.Revoked;
        membership.RevokedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Assignment)).StatusCode);
    }

    [Fact]
    public async Task DemoSessionIsForbiddenInProduction()
    {
        await using var api = await ApiHost.StartAsync("Production");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.SignIn("teacher").GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact]
    public async Task OpenApiIncludesBearerAndNamedOperations()
    {
        await using var api = await ApiHost.StartAsync();
        var doc = await api.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var components = doc.GetProperty("components");
        Assert.Equal("bearer", components.GetProperty("securitySchemes").GetProperty("LocalSession").GetProperty("scheme").GetString());
        var schemas = components.GetProperty("schemas");
        Assert.Equal("teacher", schemas.GetProperty("CourseRole").GetProperty("enum")[0].GetString());
        Assert.Equal("reviewer", schemas.GetProperty("Role").GetProperty("enum")[3].GetString());
        Assert.Equal("integer", schemas.GetProperty("StartInput").GetProperty("properties")
            .GetProperty("expectedVersion").GetProperty("type").GetString());
        var operation = doc.GetProperty("paths").GetProperty("/api/v1/me").GetProperty("get");
        Assert.Equal("getMe", operation.GetProperty("operationId").GetString());
        Assert.True(operation.GetProperty("responses").TryGetProperty("401", out _));
    }
}

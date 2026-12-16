using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Cycles;
using Application.Enums;
using Data.Seeding;
using Microsoft.EntityFrameworkCore;
using Tests.Support;

namespace Tests.Api;

public class CycleTests
{
    [Fact]
    public async Task AvailableAssignmentsAreTeacherOnlyAndDraftIsHiddenFromStudents()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/me");
        var course = me.GetProperty("courses")[0].GetProperty("course").GetProperty("id").GetGuid();
        var list = $"/api/v1/cycles?courseId={course}";
        var empty = await (await client.GetAsync(list)).ReadAsync<MyCycles>();
        Assert.Empty(empty.Items);
        Assert.Equal(DemoData.AssignmentId, Assert.Single(empty.AvailableAssignments).Id);

        var draft = await client.AssignAsync(await client.CreateAsync(), database);
        var teacher = await (await client.GetAsync(list)).ReadAsync<MyCycles>();
        Assert.Single(teacher.Items);
        Assert.Empty(teacher.AvailableAssignments);
        var student = await (await api.SignIn("oleg").GetAsync(list)).ReadAsync<MyCycles>();
        Assert.Empty(student.Items);
        Assert.Empty(student.AvailableAssignments);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Workflow.Cycle(draft.Cycle.Id))).StatusCode);
        var assignment = await client.GetFromJsonAsync<JsonElement>(Workflow.Assignment);
        Assert.Equal(JsonValueKind.Null, assignment.GetProperty("cycle").ValueKind);
    }

    [Fact]
    public async Task OverviewAndCountsFollowCurrentRolesInEachEntry()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var started = await client.StartAsync(database);
        var url = Workflow.Cycle(started.Id);
        var teacher = await (await client.GetAsync(url)).ReadAsync<Cycle>();
        Assert.Equal(2, teacher.Entries.Length);
        Assert.All(teacher.Entries, e => Assert.NotNull(e.AssignmentReason));

        var mila = await (await api.SignIn("mila").GetAsync(url)).ReadAsync<Cycle>();
        Assert.Equal(1, mila.Counts.Teams);
        var orbit = Assert.Single(mila.Entries);
        Assert.Equal("Орбита", orbit.Team.Name);
        Assert.Contains(Role.Coordinator, orbit.Roles);
        Assert.Null(orbit.AssignmentReason);
        var list = $"/api/v1/cycles?courseId={started.Course.Id}";
        var oleg = await (await api.SignIn("oleg").GetAsync(list)).ReadAsync<MyCycles>();
        var item = Assert.Single(oleg.Items);
        Assert.Equal([Role.Member, Role.Reviewer], item.Roles);
        Assert.Equal(started.Deadlines.SubmissionDueAt, item.NextDueAt);
        var overview = await (await client.GetAsync(url)).ReadAsync<Cycle>();
        Assert.Equal(2, overview.Counts.Teams);
        Assert.All(overview.Entries, e => Assert.Null(e.AssignmentReason));
        Assert.Equal([Role.Reviewer], overview.Entries.Single(e => e.Team.Name == "Вектор").Roles);

        await using var db = database.Open();
        await db.TeamMemberships.Where(m => m.User.Subject == "demo:oleg")
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.LeftAt, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
        Assert.Empty((await (await client.GetAsync(list)).ReadAsync<MyCycles>()).Items);
    }
}

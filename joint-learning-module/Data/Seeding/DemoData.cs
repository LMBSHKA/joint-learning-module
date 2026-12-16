using Microsoft.EntityFrameworkCore;
using Models.Entities;
using Models.Enums;

namespace Data.Seeding;

public static class DemoData
{
    public static readonly Guid AssignmentId = Guid.Parse("00000000-0000-4000-8000-000000000003");

    public static async Task SeedAsync(ReviewDb db)
    {
        if (await db.Assignments.AnyAsync(x => x.Id == AssignmentId))
            return;

        var now = DateTimeOffset.UtcNow;
        var course = new Course
        {
            Title = "Совместное обучение",
            Term = "Осенний семестр",
            Timezone = "Asia/Yekaterinburg"
        };
        var orbit = new Team { Course = course, Name = "Орбита" };
        var vector = new Team { Course = course, Name = "Вектор" };
        db.Assignments.Add(new Assignment
        {
            Id = AssignmentId,
            Course = course,
            DisplayNumber = "03",
            Title = "Анализ результатов опроса",
            Format = "Командный отчёт в PDF",
            ExpectedResult = "Анализ ответов и выводы команды"
        });

        AddMember("teacher", "Анна Петрова");
        AddMember("mila", "Мила Юдина", orbit, "Подготовка отчёта");
        AddMember("oleg", "Олег Ким", orbit, "Анализ ответов");
        AddMember("ivan", "Иван Орлов", vector, "Подготовка отчёта");
        AddMember("vera", "Вера Смирнова", vector);
        await db.SaveChangesAsync();

        void AddMember(string subject, string name, Team? team = null, string? responsibility = null)
        {
            var user = new User { Subject = $"demo:{subject}", DisplayName = name, CreatedAt = now };
            db.CourseMemberships.Add(new CourseMembership
            {
                User = user,
                Course = course,
                Role = team == null ? CourseRole.Teacher : CourseRole.Student,
                CreatedAt = now
            });
            if (team != null)
            {
                db.TeamMemberships.Add(new TeamMembership
                {
                    User = user,
                    Team = team,
                    Responsibility = responsibility,
                    JoinedAt = now
                });
            }
        }
    }
}

using Application.DTO.Courses;
using Models.Entities;

namespace Application.Mapping;

internal static class CourseMapping
{
    internal static CourseInfo ToInfo(this Course course) =>
        new(course.Id, course.Title, course.Timezone, course.Term);

    internal static AssignmentRef ToRef(this Assignment assignment) =>
        new(assignment.Id, assignment.Title, assignment.DisplayNumber);
}

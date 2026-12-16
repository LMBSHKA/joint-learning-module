using Application.Interfaces.Persistence;
using Application.Interfaces.Repositories;
using Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Review.Api;

namespace Tests.Architecture;

public class DependencyTests
{
    [Fact]
    public void ControllersDependOnApplicationContracts()
    {
        var controllers = typeof(Program).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(ControllerBase)));
        Assert.NotEmpty(controllers);
        foreach (var controller in controllers)
        {
            var parameters = Assert.Single(controller.GetConstructors()).GetParameters();
            Assert.All(parameters, p => Assert.True(p.ParameterType.IsInterface, p.ParameterType.Name));
        }
    }

    [Fact]
    public void ApplicationDoesNotReferenceDataOrEntityFramework()
    {
        var references = typeof(IUnitOfWork).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference => reference.Name == typeof(ReviewDb).Assembly.GetName().Name);
        Assert.DoesNotContain(references, reference => reference.Name == typeof(DbContext).Assembly.GetName().Name);
    }

    [Fact]
    public void RepositoryContractsDoNotExposeQueryableResults()
    {
        var contracts = typeof(IRepository<>).Assembly.GetTypes()
            .Where(type => type.IsInterface && type.Namespace == typeof(IRepository<>).Namespace);

        foreach (var method in contracts.SelectMany(type => type.GetMethods()))
            Assert.False(typeof(IQueryable).IsAssignableFrom(method.ReturnType), method.Name);
    }
}

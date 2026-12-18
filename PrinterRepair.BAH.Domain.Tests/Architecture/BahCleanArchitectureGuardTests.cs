using System.Reflection;
using System.Runtime.CompilerServices;
using NetArchTest.Rules;
using PrinterRepair.BAH.Application.Repositories;
using PrinterRepair.BAH.Domain.Aggregates;
using PrinterRepair.BAH.Domain.Exceptions;
using PrinterRepair.BAH.Infrastructure;

namespace PrinterRepair.BAH.Domain.Tests.Architecture;

public sealed class BahCleanArchitectureGuardTests
{
    private static readonly Assembly DomainAssembly = typeof(ServiceInvoice).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(IServiceInvoiceRepository).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(DependencyInjection).Assembly;

    [Fact]
    public void Domain_Should_Not_Depend_On_Application_Infrastructure_Or_Frameworks()
    {
        TestResult result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "PrinterRepair.BAH.Application",
                "PrinterRepair.BAH.Infrastructure",
                "PrinterRepair.BAH.Presentation",
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore",
                "System.Net.Http",
                "Confluent.Kafka")
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"FF-01 violated! BAH Domain layer has forbidden dependencies: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Domain_Types_Should_Not_Have_Public_Mutable_Property_Setters()
    {
        var typesWithPublicMutableSetters = DomainAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && !t.IsSubclassOf(typeof(Exception)))
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(p => p.SetMethod is not null
                        && p.SetMethod.IsPublic
                        && !p.SetMethod.ReturnParameter
                            .GetRequiredCustomModifiers()
                            .Contains(typeof(IsExternalInit)))
            .Select(p => $"{p.DeclaringType?.Name}.{p.Name}")
            .ToList();

        Assert.Empty(typesWithPublicMutableSetters);
    }

    [Fact]
    public void Domain_Exceptions_Should_Inherit_From_DomainException_And_Be_Sealed()
    {
        TestResult result = Types.InAssembly(DomainAssembly)
            .That()
            .ResideInNamespaceMatching(@"\.Domain\.Exceptions")
            .And()
            .AreNotAbstract()
            .Should()
            .Inherit(typeof(DomainException))
            .And()
            .BeSealed()
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"FF-02 violated! Invalid BAH domain exceptions: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Application_Should_Not_Depend_On_Infrastructure_Or_Presentation_And_Handlers_Should_Be_Internal_Sealed()
    {
        TestResult dependencyResult = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "PrinterRepair.BAH.Infrastructure",
                "PrinterRepair.BAH.Presentation")
            .GetResult();

        Assert.True(dependencyResult.IsSuccessful,
            $"FF-03 violated! BAH Application references outer layers: {string.Join(", ", dependencyResult.FailingTypeNames ?? [])}");

        TestResult handlerResult = Types.InAssembly(ApplicationAssembly)
            .That()
            .HaveNameEndingWith("CommandHandler")
            .Or()
            .HaveNameEndingWith("QueryHandler")
            .Should()
            .NotBePublic()
            .And()
            .BeSealed()
            .GetResult();

        Assert.True(handlerResult.IsSuccessful,
            $"FF-03 violated! BAH CQRS handlers must be internal sealed: {string.Join(", ", handlerResult.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Infrastructure_Repositories_DbContext_Stores_And_Gateways_Should_Not_Be_Public()
    {
        TestResult result = Types.InAssembly(InfrastructureAssembly)
            .That()
            .HaveNameEndingWith("Repository")
            .Or()
            .HaveNameEndingWith("DbContext")
            .Or()
            .HaveNameEndingWith("Store")
            .Or()
            .HaveNameEndingWith("Adapter")
            .Should()
            .NotBePublic()
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"FF-04 violated! BAH Infrastructure implementations must be internal: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Bah_Microservice_Should_Not_Reference_Other_Microservices()
    {
        TestResult result = Types.InAssemblies([DomainAssembly, ApplicationAssembly, InfrastructureAssembly])
            .ShouldNot()
            .HaveDependencyOnAny(
                "PrinterRepair.Diagnostics",
                "PrinterRepair.Identification")
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"FF-05 violated! Cross-microservice dependency detected: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }
}

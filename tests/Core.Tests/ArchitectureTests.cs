using Core.Domain;

namespace Core.Tests;

// «Вартовий» архітектури: Core не залежить від EF Core та ASP.NET Core
public class ArchitectureTests
{
    [Fact]
    public void Core_DoesNotReference_Infrastructure_Or_Web_Frameworks()
    {
        var forbidden = typeof(Order).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
                        || n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
                        || n == "Infrastructure");

        Assert.Empty(forbidden);
    }
}

namespace Floodlight.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

public class DesignTimeDbContextFactory
{
    public GameDbContext CreateDbContext(string[] args)
    {
        return new GameDbContext();
    }
}
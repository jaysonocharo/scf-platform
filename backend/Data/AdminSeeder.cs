using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ScfPlatform.Api.Models;

namespace ScfPlatform.Api.Data;

public static class AdminSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();

        const string adminEmail = "mogakajayson@gmail.com";
        if (await db.Users.AnyAsync(u => u.Email == adminEmail))
            return;

        var admin = new User
        {
            Email = adminEmail,
            FullName = "System Administrator Jayson",
            Role = "ADMIN",
            KycStatus = "VERIFIED"
        };
        admin.PasswordHash = hasher.HashPassword(admin, "Admin123!");

        db.Users.Add(admin);
        await db.SaveChangesAsync();
    }
}
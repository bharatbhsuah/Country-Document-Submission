using CountryDocs.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CountryDocs.Infrastructure;

public static class DevelopmentSeeder
{
    public static async Task SeedAsync(AppDbContext dbContext)
    {
        if (await dbContext.Users.AnyAsync()) return;
        var hasher = new PasswordHasher<User>();
        var users = new[]
        {
            CreateUser("Norway Editor", "editor.no@example.test", UserRole.Editor), CreateUser("Sweden Editor", "editor.se@example.test", UserRole.Editor), CreateUser("Multi Editor", "editor.multi@example.test", UserRole.Editor),
            CreateUser("Norway Reviewer 1", "reviewer.no1@example.test", UserRole.Reviewer), CreateUser("Norway Reviewer 2", "reviewer.no2@example.test", UserRole.Reviewer), CreateUser("Sweden Reviewer", "reviewer.se@example.test", UserRole.Reviewer), CreateUser("Denmark Reviewer", "reviewer.dk@example.test", UserRole.Reviewer)
        };
        foreach (var user in users) user.PasswordHash = hasher.HashPassword(user, "Passw0rd!dev");
        dbContext.Countries.AddRange(new Country { Code = "NO", Name = "Norway" }, new Country { Code = "SE", Name = "Sweden" }, new Country { Code = "DK", Name = "Denmark" });
        dbContext.Users.AddRange(users);
        dbContext.UserCountries.AddRange(
            Link(users[0], "NO"), Link(users[1], "SE"), Link(users[2], "NO"), Link(users[2], "SE"), Link(users[3], "NO"), Link(users[4], "NO"), Link(users[5], "SE"), Link(users[6], "DK"));
        foreach (var country in new[] { "NO", "SE", "DK" }) dbContext.Recipients.AddRange(new Recipient { Id = Guid.NewGuid(), Name = $"Ministry Office {country}", CountryCode = country }, new Recipient { Id = Guid.NewGuid(), Name = $"Regional Council {country}", CountryCode = country });
        await dbContext.SaveChangesAsync();
    }

    private static User CreateUser(string name, string email, UserRole role) => new() { Id = Guid.NewGuid(), Name = name, Email = email, Role = role, PasswordHash = string.Empty };
    private static UserCountry Link(User user, string countryCode) => new() { UserId = user.Id, CountryCode = countryCode };
}

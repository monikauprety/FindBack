using FindBack.Application.Reports;
using FindBack.Application.Services;
using FindBack.Domain;
using FindBack.Matching;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FindBack.Infrastructure.Data;

/// <summary>
/// Runtime seeding: roles, an optional bootstrap administrator (from configuration/environment) and, in the
/// Development environment only, a synthetic demonstration dataset. No real personal data is seeded.
/// </summary>
public sealed class DataSeeder(
    FindBackDbContext db,
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole<Guid>> roles,
    JobQueue jobs,
    IConfiguration config,
    IHostEnvironment env,
    TimeProvider clock,
    ILogger<DataSeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        foreach (var role in new[] { Roles.User, Roles.Admin })
        {
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole<Guid>(role) { Id = Guid.NewGuid() });
        }

        var adminEmail = config["Seed:AdminEmail"];
        // The administrator has no local password: signing in with Firebase using this (verified) email links to it.
        if (!string.IsNullOrWhiteSpace(adminEmail))
            await EnsureUserAsync(adminEmail, config["Seed:AdminName"] ?? "Administrator", "+10000000000", Roles.Admin);

        if (env.IsDevelopment() && config.GetValue<bool>("DevSeed:Enabled"))
            await SeedDemoAsync(ct);
    }

    private async Task<ApplicationUser> EnsureUserAsync(string email, string name, string phone, string role)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = name,
                PhoneNumber = phone,
                AccountState = AccountState.Active,
                CreatedAt = now.AddDays(-30), // past the limits for new accounts
                ConsentVersion = "seed",
                ConsentAcceptedAt = now
            };
            var result = await users.CreateAsync(user);
            if (!result.Succeeded)
                throw new InvalidOperationException("Could not create seed user: " + string.Join("; ", result.Errors.Select(e => e.Description)));
            logger.LogInformation("Seeded {Role} account.", role);
        }

        if (!await users.IsInRoleAsync(user, Roles.User)) await users.AddToRoleAsync(user, Roles.User);
        if (role == Roles.Admin && !await users.IsInRoleAsync(user, Roles.Admin)) await users.AddToRoleAsync(user, Roles.Admin);
        return user;
    }

    /// <summary>Synthetic demo data (Development only). Coordinates are fictional demonstration values.</summary>
    private async Task SeedDemoAsync(CancellationToken ct)
    {
        if (await db.LostItems.AnyAsync(ct) || await db.FoundItems.AnyAsync(ct)) return;

        await EnsureUserAsync("admin@findback.test", "Demo Administrator", "+10000000001", Roles.Admin);
        var alice = await EnsureUserAsync("alice@findback.test", "Alice Demo", "+10000000002", Roles.User);
        var bob = await EnsureUserAsync("bob@findback.test", "Bob Demo", "+10000000003", Roles.User);
        var carol = await EnsureUserAsync("carol@findback.test", "Carol Demo", "+10000000004", Roles.User);

        var places = new (string Name, string Area, double Lat, double Lon)[]
        {
            ("Central Library", "North Campus", 10.0012, 10.0021),
            ("Student Union Building", "North Campus", 10.0035, 10.0040),
            ("Science Block", "North Campus", 10.0050, 10.0010),
            ("Main Bus Station", "City Centre", 10.0200, 10.0300),
            ("City Market", "City Centre", 10.0230, 10.0280),
            ("Riverside Park", "Riverside", 10.0400, 10.0100),
            ("Sports Complex", "South Campus", 9.9900, 10.0050)
        };
        var now = clock.GetUtcNow().UtcDateTime;
        var locs = places.Select(p => new Location
        {
            Name = p.Name, NormalizedName = TextNormalizer.Normalize(p.Name), AreaOrCity = p.Area, NormalizedArea = TextNormalizer.Normalize(p.Area),
            Latitude = p.Lat, Longitude = p.Lon, IsCurated = true, CreatedAt = now
        }).ToList();
        db.Locations.AddRange(locs);
        await db.SaveChangesAsync(ct);

        var today = DateOnly.FromDateTime(now);
        var lost = new List<LostItem>
        {
            Lost(alice.Id, 51, "Black leather wallet", "Black leather bifold wallet with a small scratch on the front. Contains a library card.", "black", "Fossil", null, "leather", locs[0].Id, today.AddDays(-3)),
            Lost(alice.Id, 11, "Blue Samsung phone", "Samsung Galaxy phone in a dark blue silicone case with a cracked screen protector.", "blue", "Samsung", "Galaxy A54", null, locs[3].Id, today.AddDays(-6)),
            Lost(carol.Id, 31, "Keys on red lanyard", "Three keys on a red lanyard with a small bottle-opener keyring.", "red", null, null, "metal", locs[1].Id, today.AddDays(-2)),
            Lost(carol.Id, 52, "Prescription glasses", "Thin silver metal-framed glasses in a brown case.", "silver", null, null, "metal", locs[2].Id, today.AddDays(-10))
        };
        var found = new List<FoundItem>
        {
            Found(bob.Id, 51, "Wallet found in library", "Found a black wallet on a study desk on the second floor.", "black", null, null, "leather", locs[0].Id, today.AddDays(-2), "Library front desk", "Name on the library card inside"),
            Found(bob.Id, 11, "Samsung smartphone with blue case", "Phone with navy blue cover found on a bench near the ticket office.", "navy", "Samsung", null, null, locs[3].Id, today.AddDays(-5), "With the finder", "Lock-screen wallpaper"),
            Found(bob.Id, 41, "Green backpack", "Green backpack with a water bottle in the side pocket.", "green", "Jansport", null, "canvas", locs[5].Id, today.AddDays(-1), "Park office", "Contents of the front pocket")
        };
        db.LostItems.AddRange(lost);
        db.FoundItems.AddRange(found);
        await db.SaveChangesAsync(ct);

        foreach (var r in lost) await jobs.EnqueueMatchAsync(ItemType.Lost, r.Id, ct);
        foreach (var r in found) await jobs.EnqueueMatchAsync(ItemType.Found, r.Id, ct);
        foreach (ItemReport r in lost.Cast<ItemReport>().Concat(found))
            db.ReportStatusHistory.Add(new ReportStatusHistory { ItemType = r.ItemType, ItemId = r.Id, ToStatus = ReportStatusCode.Active, ChangedByUserId = r.UserId, Note = "Report created", ChangedAt = now });
        await db.SaveChangesAsync(ct);
        jobs.Signal();
        logger.LogInformation("Seeded synthetic demonstration data (Development).");

        LostItem Lost(Guid user, int cat, string title, string desc, string? color, string? brand, string? model, string? material, int loc, DateOnly date)
        {
            var r = new LostItem
            {
                UserId = user, CategoryId = cat, Title = title, Description = desc, Color = color, Brand = brand, Model = model, Material = material,
                LocationId = loc, LostDate = date, StatusCode = ReportStatusCode.Active, PreferredContactMethod = ContactMethod.Email, CreatedAt = now, UpdatedAt = now
            };
            SearchFields.Apply(r);
            return r;
        }

        FoundItem Found(Guid user, int cat, string title, string desc, string? color, string? brand, string? model, string? material, int loc, DateOnly date, string held, string withheld)
        {
            var r = new FoundItem
            {
                UserId = user, CategoryId = cat, Title = title, Description = desc, Color = color, Brand = brand, Model = model, Material = material,
                LocationId = loc, FoundDate = date, StatusCode = ReportStatusCode.Active, PreferredContactMethod = ContactMethod.Email, CreatedAt = now, UpdatedAt = now,
                HoldingArrangement = HoldingArrangement.HandedToOffice, HoldingLocation = held, WithheldDetails = withheld,
                Questions = ["Describe something about the item that is not mentioned in this listing."]
            };
            SearchFields.Apply(r);
            return r;
        }
    }
}

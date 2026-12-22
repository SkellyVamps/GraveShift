// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// GraveShift additions to the database model. They sit here, beside Model.Goob.cs, because a partial class
// cannot span assemblies.
public abstract partial class ServerDbContext
{
    public DbSet<MeritEntry> MeritEntry { get; set; } = default!;

    private static void GraveShiftOnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MeritEntry>()
            .HasOne(e => e.Receiver)
            .WithMany()
            .HasForeignKey(e => e.ReceiverUserId)
            .HasPrincipalKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// One row of the service record ledger (merits and demerits). Rows are only ever inserted; afterwards only
/// <see cref="Status"/> changes.
/// </summary>
[Table("gs_merit_entry")]
[Index(nameof(ReceiverUserId))]
[Index(nameof(GiverUserId), nameof(IssuedAt))]
[Index(nameof(RoundId), nameof(Status))]
public sealed class MeritEntry
{
    [Key]
    public int Id { get; set; }

    [Required, ForeignKey("Receiver")]
    public Guid ReceiverUserId { get; set; }

    public Player Receiver { get; set; } = default!;

    /// <summary>
    /// The account that recorded the entry. A plain column without a foreign key, so that erasing a giver
    /// never deletes other players' history. Null for an administrator or the game itself.
    /// </summary>
    public Guid? GiverUserId { get; set; }

    [Required, StringLength(64)]
    public string Department { get; set; } = default!;

    public int Amount { get; set; }

    /// <summary>
    /// A MeritEntryKind value.
    /// </summary>
    public int Kind { get; set; }

    /// <summary>
    /// A MeritEntryStatus value.
    /// </summary>
    public int Status { get; set; }

    [Required, StringLength(64)]
    public string ReasonId { get; set; } = default!;

    [StringLength(200)]
    public string? Note { get; set; }

    /// <summary>
    /// The giver's character name at the time.
    /// </summary>
    [StringLength(64)]
    public string? GiverName { get; set; }

    /// <summary>
    /// The giver's job prototype id at the time.
    /// </summary>
    [StringLength(64)]
    public string? GiverJob { get; set; }

    /// <summary>
    /// The receiver's character name at the time.
    /// </summary>
    [StringLength(64)]
    public string? ReceiverName { get; set; }

    /// <summary>
    /// The round the entry was recorded in. A plain column without a foreign key; can be 0.
    /// </summary>
    public int RoundId { get; set; }

    /// <summary>
    /// Always UTC.
    /// </summary>
    public DateTime IssuedAt { get; set; }
}

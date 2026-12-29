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
    // Standing points: counters, history, rounds worked and the exams.
    public DbSet<StandingCounter> StandingCounter { get; set; } = default!;
    public DbSet<StandingChange> StandingChange { get; set; } = default!;
    public DbSet<StandingJobRounds> StandingJobRounds { get; set; } = default!;
    public DbSet<StandingExam> StandingExam { get; set; } = default!;

    private static void GraveShiftOnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StandingCounter>()
            .HasOne(e => e.Player)
            .WithMany()
            .HasForeignKey(e => e.PlayerUserId)
            .HasPrincipalKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<StandingCounter>()
            .ToTable(t => t.HasCheckConstraint("StandingPointsNotNegative", "points >= 0"));

        modelBuilder.Entity<StandingChange>()
            .HasOne(e => e.Receiver)
            .WithMany()
            .HasForeignKey(e => e.ReceiverUserId)
            .HasPrincipalKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<StandingJobRounds>()
            .HasOne(e => e.Player)
            .WithMany()
            .HasForeignKey(e => e.PlayerUserId)
            .HasPrincipalKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<StandingExam>()
            .HasOne(e => e.Player)
            .WithMany()
            .HasForeignKey(e => e.PlayerUserId)
            .HasPrincipalKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        GraveShiftDiscordOnModelCreating(modelBuilder);
    }
}

/// <summary>
/// The standing points of one account in one department. A cache of the ordered replay of that account's
/// <see cref="StandingChange"/> rows; created on the first change.
/// </summary>
[Table("gs_standing")]
[Index(nameof(PlayerUserId), nameof(Department), IsUnique = true)]
public sealed class StandingCounter
{
    [Key]
    public int Id { get; set; }

    [Required, ForeignKey("Player")]
    public Guid PlayerUserId { get; set; }

    public Player Player { get; set; } = default!;

    /// <summary>
    /// A department prototype id.
    /// </summary>
    [Required, StringLength(64)]
    public string Department { get; set; } = default!;

    /// <summary>
    /// 0 to the maximum. Checked on save, so that two writers cannot both build on the same old value.
    /// </summary>
    [ConcurrencyCheck]
    public int Points { get; set; }
}

/// <summary>
/// One row of the standing points history. Rows are inserted; afterwards only <see cref="Status"/>,
/// <see cref="Applied"/> and the two antagonist marks change. The id is also the order of the replay.
/// </summary>
[Table("gs_standing_change")]
[Index(nameof(ReceiverUserId), nameof(Department), nameof(Id))]
[Index(nameof(AuthorUserId), nameof(ReceiverUserId), nameof(IssuedAt))]
[Index(nameof(RoundId), nameof(Status))]
public sealed class StandingChange
{
    [Key]
    public int Id { get; set; }

    [Required, ForeignKey("Receiver")]
    public Guid ReceiverUserId { get; set; }

    public Player Receiver { get; set; } = default!;

    /// <summary>
    /// The account that made the change. A plain column without a foreign key, so that erasing an author
    /// never deletes other players' history. Null for Central Command and the game itself.
    /// </summary>
    public Guid? AuthorUserId { get; set; }

    [Required, StringLength(64)]
    public string Department { get; set; } = default!;

    /// <summary>
    /// What was asked for, signed. 0 for rows that move nothing.
    /// </summary>
    public int Amount { get; set; }

    /// <summary>
    /// Administrator "set" rows only: the counter becomes this value.
    /// </summary>
    public int? SetValue { get; set; }

    /// <summary>
    /// What the row moved the counter by, as of the last replay it took part in.
    /// </summary>
    public int Applied { get; set; }

    /// <summary>
    /// A StandingChangeKind value.
    /// </summary>
    public int Kind { get; set; }

    /// <summary>
    /// A StandingChangeStatus value.
    /// </summary>
    public int Status { get; set; }

    /// <summary>
    /// Server-only mark: the receiver was an antagonist when the change was made.
    /// </summary>
    public bool Antag { get; set; }

    /// <summary>
    /// Server-only mark: the author was an antagonist when the change was made.
    /// </summary>
    public bool AuthorAntag { get; set; }

    /// <summary>
    /// For an overturn row, the id of the decision it reverses.
    /// </summary>
    public int? RelatedId { get; set; }

    /// <summary>
    /// Job changes only: job prototype ids.
    /// </summary>
    [StringLength(64)]
    public string? JobFrom { get; set; }

    [StringLength(64)]
    public string? JobTo { get; set; }

    [Required, StringLength(200)]
    public string Reason { get; set; } = default!;

    /// <summary>
    /// Names and job prototype ids as they were at the time.
    /// </summary>
    [StringLength(64)]
    public string? AuthorName { get; set; }

    [StringLength(64)]
    public string? AuthorJob { get; set; }

    [StringLength(64)]
    public string? ReceiverName { get; set; }

    [StringLength(64)]
    public string? ReceiverJob { get; set; }

    /// <summary>
    /// The round the change was made in. A plain column without a foreign key; can be 0.
    /// </summary>
    public int RoundId { get; set; }

    /// <summary>
    /// Always UTC.
    /// </summary>
    public DateTime IssuedAt { get; set; }
}

/// <summary>
/// How many rounds an account has worked in a job. Counted when the account spawns in the job, at most once
/// per round. Display only.
/// </summary>
[Table("gs_job_rounds")]
[Index(nameof(PlayerUserId), nameof(Job), IsUnique = true)]
public sealed class StandingJobRounds
{
    [Key]
    public int Id { get; set; }

    [Required, ForeignKey("Player")]
    public Guid PlayerUserId { get; set; }

    public Player Player { get; set; } = default!;

    /// <summary>
    /// A job prototype id.
    /// </summary>
    [Required, StringLength(64)]
    public string Job { get; set; } = default!;

    public int Rounds { get; set; }

    /// <summary>
    /// The round that was counted last, so that one round is never counted twice.
    /// </summary>
    public int LastRoundId { get; set; }
}

/// <summary>
/// One exam of one account: at most one row per account and exam. A pass is permanent; a fail keeps its time
/// for the retry wait.
/// </summary>
[Table("gs_exam")]
[Index(nameof(PlayerUserId), nameof(Exam), IsUnique = true)]
public sealed class StandingExam
{
    [Key]
    public int Id { get; set; }

    [Required, ForeignKey("Player")]
    public Guid PlayerUserId { get; set; }

    public Player Player { get; set; } = default!;

    /// <summary>
    /// An exam prototype id. "Default" is the command exam.
    /// </summary>
    [Required, StringLength(64)]
    public string Exam { get; set; } = default!;

    public bool Passed { get; set; }

    /// <summary>
    /// Always UTC. Null until passed.
    /// </summary>
    public DateTime? PassedAt { get; set; }

    /// <summary>
    /// The score of the pass ("8/10"), or who marked it as passed.
    /// </summary>
    [StringLength(64)]
    public string? PassedNote { get; set; }

    /// <summary>
    /// When the account last failed. Always UTC. Null when it never failed.
    /// </summary>
    public DateTime? LastFailedAt { get; set; }

    /// <summary>
    /// How many attempts were handed in, passes and fails alike.
    /// </summary>
    public int Attempts { get; set; }
}

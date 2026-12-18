using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Wafer.Models;

namespace Wafer.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<RideSession> RideSessions => Set<RideSession>();
    public DbSet<MatchParticipant> MatchParticipants => Set<MatchParticipant>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<SafetyReport> SafetyReports => Set<SafetyReport>();
    public DbSet<WalletTransaction> WalletTransactions => Set<WalletTransaction>();
    public DbSet<UserMoment> UserMoments => Set<UserMoment>();
    public DbSet<MomentComment> MomentComments => Set<MomentComment>();
    public DbSet<DirectMessage> DirectMessages => Set<DirectMessage>();
    public DbSet<ThreadReadReceipt> ThreadReadReceipts => Set<ThreadReadReceipt>();
    public DbSet<ChatKickVote> ChatKickVotes => Set<ChatKickVote>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<RideSession>()
            .HasOne(r => r.HostUser)
            .WithMany()
            .HasForeignKey(r => r.HostUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<MatchParticipant>()
            .HasOne(p => p.PassengerUser)
            .WithMany()
            .HasForeignKey(p => p.PassengerUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<ChatMessage>()
            .HasOne(m => m.SenderUser)
            .WithMany()
            .HasForeignKey(m => m.SenderUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<SafetyReport>()
            .HasOne(s => s.ReporterUser)
            .WithMany()
            .HasForeignKey(s => s.ReporterUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<SafetyReport>()
            .HasOne(s => s.ReportedUser)
            .WithMany()
            .HasForeignKey(s => s.ReportedUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<DirectMessage>()
            .HasOne(d => d.SenderUser)
            .WithMany()
            .HasForeignKey(d => d.SenderUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<DirectMessage>()
            .HasOne(d => d.RecipientUser)
            .WithMany()
            .HasForeignKey(d => d.RecipientUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<MomentComment>()
            .HasOne(c => c.User)
            .WithMany()
            .HasForeignKey(c => c.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<WalletTransaction>()
            .HasOne(t => t.User)
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<UserMoment>()
            .HasOne(m => m.User)
            .WithMany()
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
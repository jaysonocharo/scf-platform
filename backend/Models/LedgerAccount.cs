using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ScfPlatform.Api.Models;

[Table("ledger_accounts")]
public class LedgerAccount
{
    [Key]
    [Column("account_id")]
    public Guid AccountId { get; set; } = Guid.NewGuid();

    [Column("user_id")]
    public Guid? UserId { get; set; }

    [Required]
    [MaxLength(30)]
    [Column("account_type")]
    public string AccountType { get; set; } = string.Empty;

    [Required]
    [MaxLength(3)]
    [Column("currency")]
    public string Currency { get; set; } = "KES";

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    [ForeignKey(nameof(UserId))]
    public User? User { get; set; }
}
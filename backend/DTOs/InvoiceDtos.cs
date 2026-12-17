using System.Text.Json.Serialization;

namespace ScfPlatform.Api.DTOs;

public record EtimsExtractResponse(
    [property: JsonPropertyName("file_sha256")] string FileSha256,
    [property: JsonPropertyName("qr_found")] bool QrFound,
    [property: JsonPropertyName("qr_raw")] string? QrRaw,
    [property: JsonPropertyName("qr_valid")] bool QrValid,
    [property: JsonPropertyName("qr_host")] string? QrHost,
    [property: JsonPropertyName("qr_seller_pin")] string? QrSellerPin,
    [property: JsonPropertyName("qr_branch_id")] string? QrBranchId,
    [property: JsonPropertyName("qr_receipt_signature")] string? QrReceiptSignature,
    [property: JsonPropertyName("invoice_number")] string? InvoiceNumber,
    [property: JsonPropertyName("cu_invoice_number")] string? CuInvoiceNumber,
    [property: JsonPropertyName("seller_pin")] string? SellerPin,
    [property: JsonPropertyName("buyer_pin")] string? BuyerPin,
    [property: JsonPropertyName("issue_date")] string? IssueDate,
    [property: JsonPropertyName("due_date")] string? DueDate,
    [property: JsonPropertyName("total_amount")] decimal? TotalAmount,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("seller_pin_mismatch")] bool SellerPinMismatch
);

public record InvoiceResponse(
    Guid InvoiceId,
    Guid SmeUserId,
    string SmeName,
    Guid BuyerId,
    string BuyerName,
    string BuyerKraPin,
    string InvoiceNumber,
    decimal FaceValue,
    DateOnly IssueDate,
    DateOnly DueDate,
    string EtimsControlHash,
    decimal? PredictedDelayDays,
    string? RiskTier,
    string Status,
    DateTimeOffset? SettledAt,
    DateTimeOffset CreatedAt,
    string? DueDateSource = null,
    string? EtimsVerificationUrl = null
);
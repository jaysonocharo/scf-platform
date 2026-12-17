using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ScfPlatform.Api.Data;
using ScfPlatform.Api.DTOs;
using ScfPlatform.Api.Models;
using ScfPlatform.Api.Services;

namespace ScfPlatform.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class InvoicesController(
    AppDbContext db,
    MlServiceClient mlService) : ControllerBase
{
    private const long MaxPdfBytes = 10 * 1024 * 1024;
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd/MM/yyyy"];

    [HttpPost("upload")]
    [Authorize(Roles = "SME")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<InvoiceResponse>> UploadInvoice(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { error = "Please upload a non-empty PDF invoice." });

        if (!file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Only PDF files are accepted." });

        if (file.Length > MaxPdfBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge,
                new { error = "PDF exceeds the 10 MB limit." });

        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var smeUserId))
            return Unauthorized();

        var sme = await db.Users.AsNoTracking().SingleOrDefaultAsync(
            u => u.UserId == smeUserId, cancellationToken);

        if (sme is null)
            return Unauthorized();

        if (sme.KycStatus != "VERIFIED")
            return StatusCode(StatusCodes.Status403Forbidden,
                new { error = "Your SME account must be KYC VERIFIED before uploading invoices." });

        EtimsExtractResponse extracted;
        try
        {
            extracted = await mlService.ExtractEtimsAsync(file, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "Verification service is unavailable. Ensure FastAPI is running on port 8000." });
        }
        catch (InvalidOperationException ex)
        {
            return UnprocessableEntity(new { error = ex.Message });
        }

        if (!extracted.QrFound || !extracted.QrValid || string.IsNullOrWhiteSpace(extracted.QrRaw))
            return UnprocessableEntity(new { error = "Valid KRA eTIMS QR code not found in PDF." });

        if (extracted.SellerPinMismatch)
            return UnprocessableEntity(new { error = "Seller KRA PIN on invoice text does not match the eTIMS QR code." });

        if (!string.IsNullOrWhiteSpace(sme.KraPin) &&
            !string.IsNullOrWhiteSpace(extracted.SellerPin) &&
            !string.Equals(sme.KraPin, extracted.SellerPin, StringComparison.OrdinalIgnoreCase))
        {
            return UnprocessableEntity(new
            {
                error = $"Invoice Seller PIN ({extracted.SellerPin}) does not match your registered KRA PIN ({sme.KraPin})."
            });
        }

        if (string.IsNullOrWhiteSpace(extracted.BuyerPin))
            return UnprocessableEntity(new { error = "Could not extract Buyer KRA PIN from the invoice." });

        var buyer = await db.CorporateBuyers.AsNoTracking().SingleOrDefaultAsync(
            b => b.KraPin == extracted.BuyerPin.Trim().ToUpperInvariant(),
            cancellationToken);

        if (buyer is null)
        {
            return BadRequest(new
            {
                error = $"Corporate buyer with KRA PIN '{extracted.BuyerPin}' is not whitelisted on this platform."
            });
        }

        if (string.IsNullOrWhiteSpace(extracted.InvoiceNumber))
            return UnprocessableEntity(new { error = "Could not extract Invoice Number from the PDF." });

        if (!extracted.TotalAmount.HasValue || extracted.TotalAmount.Value <= 0)
            return UnprocessableEntity(new { error = "Could not extract a valid positive Total Amount from the PDF." });

        if (!TryParseDate(extracted.IssueDate, out var issueDate))
            return UnprocessableEntity(new { error = "Could not extract a valid Issue Date from the PDF." });

        DateOnly dueDate;
        string dueDateSource;
        if (TryParseDate(extracted.DueDate, out var parsedDueDate))
        {
            dueDate = parsedDueDate;
            dueDateSource = "PDF";
        }
        else
        {
            dueDate = issueDate.AddDays(buyer.PaymentTermsDays);
            dueDateSource = $"BUYER_TERMS_NET_{buyer.PaymentTermsDays}";
        }

        if (dueDate < issueDate)
            return UnprocessableEntity(new { error = "Invoice Due Date cannot be earlier than Issue Date." });

        var controlHash = ComputeSha256Hex(extracted.QrRaw.Trim());
        var normalizedInvoiceNo = extracted.InvoiceNumber.Trim();

        if (await db.Invoices.AnyAsync(i => i.EtimsControlHash == controlHash, cancellationToken))
            return Conflict(new { error = "Duplicate invoice detected: this eTIMS receipt has already been submitted." });

        if (await db.Invoices.AnyAsync(i => i.InvoiceNumber == normalizedInvoiceNo, cancellationToken))
            return Conflict(new { error = $"Invoice number '{normalizedInvoiceNo}' already exists." });

        var invoice = new Invoice
        {
            SmeUserId = sme.UserId,
            BuyerId = buyer.BuyerId,
            InvoiceNumber = normalizedInvoiceNo,
            FaceValue = Math.Round(extracted.TotalAmount.Value, 2),
            IssueDate = issueDate,
            DueDate = dueDate,
            EtimsControlHash = controlHash,
            Status = "VERIFIED"
        };

        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(
            nameof(GetInvoiceById),
            new { invoiceId = invoice.InvoiceId },
            ToResponse(
                invoice,
                sme.FullName,
                buyer.CompanyName,
                buyer.KraPin,
                dueDateSource,
                extracted.QrRaw));
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<InvoiceResponse>>> GetInvoices([FromQuery] string? status)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User.FindFirstValue(ClaimTypes.Role);
        if (!Guid.TryParse(userIdClaim, out var currentUserId))
            return Unauthorized();

        var query = db.Invoices
            .Include(i => i.SmeUser)
            .Include(i => i.Buyer)
            .AsNoTracking()
            .AsQueryable();

        if (role == "SME")
        {
            query = query.Where(i => i.SmeUserId == currentUserId);
        }
        else if (role == "INVESTOR")
        {
            query = query.Where(i => i.Status != "DRAFT");
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalizedStatus = status.Trim().ToUpperInvariant();
            query = query.Where(i => i.Status == normalizedStatus);
        }

        var invoices = await query
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync();

        var response = invoices.Select(i => ToResponse(
            i,
            i.SmeUser!.FullName,
            i.Buyer!.CompanyName,
            i.Buyer.KraPin));

        return Ok(response);
    }

    [HttpGet("{invoiceId:guid}")]
    public async Task<ActionResult<InvoiceResponse>> GetInvoiceById(Guid invoiceId)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User.FindFirstValue(ClaimTypes.Role);
        if (!Guid.TryParse(userIdClaim, out var currentUserId))
            return Unauthorized();

        var invoice = await db.Invoices
            .Include(i => i.SmeUser)
            .Include(i => i.Buyer)
            .AsNoTracking()
            .SingleOrDefaultAsync(i => i.InvoiceId == invoiceId);

        if (invoice is null)
            return NotFound(new { error = "Invoice not found." });

        if (role == "SME" && invoice.SmeUserId != currentUserId)
            return Forbid();

        if (role == "INVESTOR" && invoice.Status == "DRAFT")
            return Forbid();

        return Ok(ToResponse(
            invoice,
            invoice.SmeUser!.FullName,
            invoice.Buyer!.CompanyName,
            invoice.Buyer.KraPin));
    }

    // [HttpPatch("{invoiceId:guid}/verify")]
    // [Authorize(Roles = "ADMIN")]
    // public async Task<ActionResult<InvoiceResponse>> VerifyInvoice(Guid invoiceId)
    // {
    //     var invoice = await db.Invoices
    //         .Include(i => i.SmeUser)
    //         .Include(i => i.Buyer)
    //         .SingleOrDefaultAsync(i => i.InvoiceId == invoiceId);

    //     if (invoice is null)
    //         return NotFound(new { error = "Invoice not found." });

    //     if (invoice.Status != "DRAFT")
    //         return BadRequest(new { error = $"Only DRAFT invoices can be verified (current status: {invoice.Status})." });

    //     invoice.Status = "VERIFIED";
    //     await db.SaveChangesAsync();

    //     return Ok(ToResponse(
    //         invoice,
    //         invoice.SmeUser!.FullName,
    //         invoice.Buyer!.CompanyName,
    //         invoice.Buyer.KraPin));
    // }

    private static bool TryParseDate(string? raw, out DateOnly date)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            date = default;
            return false;
        }

        return DateOnly.TryParseExact(
            raw.Trim(),
            DateFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);
    }

    private static string ComputeSha256Hex(string input)
    {
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(hashBytes);
    }

    private static InvoiceResponse ToResponse(
        Invoice i,
        string smeName,
        string buyerName,
        string buyerKraPin,
        string? dueDateSource = null,
        string? etimsUrl = null) =>
        new(
            i.InvoiceId,
            i.SmeUserId,
            smeName,
            i.BuyerId,
            buyerName,
            buyerKraPin,
            i.InvoiceNumber,
            i.FaceValue,
            i.IssueDate,
            i.DueDate,
            i.EtimsControlHash,
            i.PredictedDelayDays,
            i.RiskTier,
            i.Status,
            i.SettledAt,
            i.CreatedAt,
            dueDateSource,
            etimsUrl);
}
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Bills the owner raises and the money that comes back against them.
///
/// A customer normally pays nothing up front, so a bill starts fully
/// outstanding and is chipped away at by payments — usually UPI or cash, often
/// several of them. Nothing about "how much is left" is stored: the balance is
/// always the total minus the payments on file, so a receipt can never go
/// missing from the arithmetic.
///
/// Every write is a POST with its target in the body — the deployment target
/// rejects PUT, DELETE and PATCH.
/// </summary>
[Authorize(Roles = "owner,superadmin")]
[Route("api/billing")]
public class BillingController(EstateHubContext db) : ApiControllerBase
{
    private IQueryable<Invoice> Full => db.Invoices
        .Include(i => i.Business)
        .Include(i => i.Lines)
        .Include(i => i.Payments);

    /// <summary>
    /// "Bed 2 · Three-bed room, first floor" for every bill raised against a
    /// bed. Looked up in one query rather than per row, and left out when the
    /// bed has since been removed — the bill still stands either way.
    /// </summary>
    private async Task<Dictionary<long, string>> BedLabelsAsync(
        IEnumerable<Invoice> invoices, CancellationToken ct)
    {
        var ids = invoices.Where(i => i.BedId is not null)
            .Select(i => i.BedId!.Value)
            .Distinct()
            .ToList();

        if (ids.Count == 0)
        {
            return [];
        }

        var rows = await db.RoomBeds
            .Where(b => ids.Contains(b.Id))
            .Select(b => new { b.Id, b.Label, Room = b.Room!.Title })
            .ToListAsync(ct);

        return rows.ToDictionary(r => r.Id, r => $"{r.Label} · {r.Room}");
    }

    /// <summary>
    /// The caller's business. A super admin looking in works on the seeded
    /// demo business, which is what the Angular app does too.
    /// </summary>
    private async Task<Guid?> MyBusiness(CancellationToken ct)
    {
        if (BusinessId is not null)
        {
            return BusinessId;
        }
        if (!IsSuperAdmin)
        {
            return null;
        }
        return await db.Businesses.OrderBy(b => b.CreatedAt)
            .Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct);
    }

    /* -------------------------------- reading ------------------------------ */

    /// <summary>Every bill this business has raised, newest first.</summary>
    [HttpGet("invoices")]
    public async Task<ActionResult<IEnumerable<InvoiceDto>>> Invoices(
        [FromQuery] string? status, CancellationToken ct = default)
    {
        var businessId = await MyBusiness(ct);
        if (businessId is null)
        {
            return Ok(Array.Empty<InvoiceDto>());
        }

        var q = Full.Where(i => i.BusinessId == businessId);

        if (!string.IsNullOrWhiteSpace(status) &&
            Enum.TryParse<InvoiceStatus>(status, ignoreCase: true, out var wanted))
        {
            q = q.Where(i => i.Status == wanted);
        }

        var rows = await q.OrderByDescending(i => i.CreatedAt).AsNoTracking().ToListAsync(ct);
        var labels = await BedLabelsAsync(rows, ct);

        return Ok(rows.Select(i => ToDto(i, Label(i, labels))));
    }

    [HttpGet("invoices/{id:guid}")]
    public async Task<ActionResult<InvoiceDto>> Get(Guid id, CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        var row = await Full.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);

        if (row is null)
        {
            return NotFound();
        }
        if (!IsSuperAdmin && row.BusinessId != businessId)
        {
            return Forbid();
        }

        return Ok(ToDto(row, (await BedLabelsAsync([row], ct)).GetValueOrDefault(row.BedId ?? 0)));
    }

    private static string? Label(Invoice i, IReadOnlyDictionary<long, string> labels) =>
        i.BedId is not null && labels.TryGetValue(i.BedId.Value, out var name) ? name : null;

    /// <summary>Headline numbers for the top of the billing screen.</summary>
    [HttpGet("summary")]
    public async Task<ActionResult<BillingSummaryDto>> Summary(CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        if (businessId is null)
        {
            return Ok(new BillingSummaryDto(0, 0, 0, 0, 0, 0, 0, []));
        }

        var rows = await Full.AsNoTracking()
            .Where(i => i.BusinessId == businessId && i.Status != InvoiceStatus.Cancelled)
            .ToListAsync(ct);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var billed = rows.Sum(Total);
        var collected = rows.Sum(i => i.Payments.Sum(p => p.Amount));

        var palette = new[] { "var(--green)", "var(--blue)", "var(--rust)", "var(--amber)", "var(--red)" };
        var byMethod = rows
            .SelectMany(i => i.Payments)
            .GroupBy(p => p.Method)
            .Select(g => new { g.Key, Total = g.Sum(p => p.Amount) })
            .OrderByDescending(x => x.Total)
            .Select((x, i) => new SliceDto(Label(x.Key), (int)x.Total, palette[i % palette.Length]))
            .ToList();

        return Ok(new BillingSummaryDto(
            rows.Count,
            billed,
            collected,
            billed - collected,
            rows.Count(i => i.Status is InvoiceStatus.Open or InvoiceStatus.PartlyPaid),
            rows.Count(i => i.Status == InvoiceStatus.Paid),
            rows.Count(i => i.DueOn is not null && i.DueOn < today && Balance(i) > 0),
            byMethod));
    }

    /* -------------------------------- writing ------------------------------ */

    [HttpPost("invoices")]
    public async Task<ActionResult<InvoiceDto>> Create(CreateInvoiceRequest req, CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        if (businessId is null)
        {
            return BadRequest(new { error = "Fill in your business profile first." });
        }
        if (string.IsNullOrWhiteSpace(req.CustomerName))
        {
            return BadRequest(new { error = "Enter the customer's name." });
        }

        var phone = NormalisePhone(req.CustomerPhone);
        if (phone is null)
        {
            return BadRequest(new { error = "Enter a valid mobile number — that is where the invoice goes." });
        }
        if (req.Lines is null || req.Lines.Count == 0)
        {
            return BadRequest(new { error = "Add at least one thing to charge for." });
        }

        // A bill can only name a bed this business actually lets.
        if (req.BedId is not null)
        {
            var bed = await db.RoomBeds
                .Where(b => b.Id == req.BedId && b.Room!.BusinessId == businessId)
                .Select(b => new { b.RoomListingId })
                .FirstOrDefaultAsync(ct);

            if (bed is null)
            {
                return BadRequest(new { error = "That bed is not one of yours." });
            }
        }

        var invoice = new Invoice
        {
            BusinessId = businessId.Value,
            Number = await NextNumberAsync(businessId.Value, ct),
            CustomerName = req.CustomerName.Trim(),
            CustomerPhone = phone,
            CustomerEmail = Clean(req.CustomerEmail),
            CustomerAddress = Clean(req.CustomerAddress),
            LeadRecipientId = req.LeadRecipientId,
            PropertyId = req.PropertyId,
            // The room is taken from the bed, never from what was sent.
            RoomId = req.BedId is null
                ? req.RoomId
                : await db.RoomBeds.Where(b => b.Id == req.BedId)
                    .Select(b => (Guid?)b.RoomListingId).FirstAsync(ct),
            BedId = req.BedId,
            Note = Clean(req.Note),
            IssuedOn = req.IssuedOn ?? DateOnly.FromDateTime(DateTime.UtcNow),
            DueOn = req.DueOn,
            TaxPercent = req.TaxPercent,
            Discount = req.Discount,
            Status = req.Draft ? InvoiceStatus.Draft : InvoiceStatus.Open
        };

        if (AddLines(invoice, req.Lines) is { } bad)
        {
            return BadRequest(new { error = bad });
        }

        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(i => i.Id == invoice.Id, ct);
        return Ok(ToDto(saved, (await BedLabelsAsync([saved], ct)).GetValueOrDefault(saved.BedId ?? 0)));
    }

    /// <summary>
    /// Replaces a bill's details and its lines. Refused once money has been
    /// received against it — the customer has a copy of what they were charged,
    /// so the way to correct a paid bill is to cancel it and raise another.
    /// </summary>
    [HttpPost("invoices/update")]
    public async Task<ActionResult<InvoiceDto>> Update(UpdateInvoiceRequest req, CancellationToken ct)
    {
        var invoice = await Owned(req.InvoiceId, ct);
        if (invoice is null)
        {
            return NotFound();
        }
        if (invoice.Payments.Count > 0)
        {
            return BadRequest(new
            {
                error = "Money has already come in against this bill, so it cannot be edited. " +
                        "Cancel it and raise a new one."
            });
        }

        var phone = NormalisePhone(req.CustomerPhone);
        if (phone is null)
        {
            return BadRequest(new { error = "Enter a valid mobile number." });
        }
        if (req.Lines is null || req.Lines.Count == 0)
        {
            return BadRequest(new { error = "Add at least one thing to charge for." });
        }

        invoice.CustomerName = req.CustomerName.Trim();
        invoice.CustomerPhone = phone;
        invoice.CustomerEmail = Clean(req.CustomerEmail);
        invoice.CustomerAddress = Clean(req.CustomerAddress);
        invoice.Note = Clean(req.Note);
        invoice.DueOn = req.DueOn;
        invoice.TaxPercent = req.TaxPercent;
        invoice.Discount = req.Discount;

        db.InvoiceLines.RemoveRange(invoice.Lines);
        invoice.Lines.Clear();
        if (AddLines(invoice, req.Lines) is { } bad)
        {
            return BadRequest(new { error = bad });
        }

        Restate(invoice);
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(i => i.Id == invoice.Id, ct);
        return Ok(ToDto(saved, (await BedLabelsAsync([saved], ct)).GetValueOrDefault(saved.BedId ?? 0)));
    }

    /// <summary>Hands a draft to the customer. From here it is owed.</summary>
    [HttpPost("invoices/issue")]
    public async Task<ActionResult<InvoiceDto>> Issue(InvoiceIdRequest req, CancellationToken ct)
    {
        var invoice = await Owned(req.InvoiceId, ct);
        if (invoice is null)
        {
            return NotFound();
        }
        if (invoice.Status != InvoiceStatus.Draft)
        {
            return BadRequest(new { error = "This bill has already been issued." });
        }

        invoice.IssuedOn = DateOnly.FromDateTime(DateTime.UtcNow);
        Restate(invoice);
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(i => i.Id == invoice.Id, ct);
        return Ok(ToDto(saved, (await BedLabelsAsync([saved], ct)).GetValueOrDefault(saved.BedId ?? 0)));
    }

    /// <summary>
    /// Writes a bill off. Kept, not deleted — a cancelled bill is part of the
    /// record, and the customer may well have a copy of it.
    /// </summary>
    [HttpPost("invoices/cancel")]
    public async Task<IActionResult> Cancel(InvoiceIdRequest req, CancellationToken ct)
    {
        var invoice = await Owned(req.InvoiceId, ct);
        if (invoice is null)
        {
            return NotFound();
        }
        if (invoice.Payments.Count > 0)
        {
            return BadRequest(new
            {
                error = "Money has come in against this bill. Remove the payments first if they were entered by mistake."
            });
        }

        invoice.Status = InvoiceStatus.Cancelled;
        invoice.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /* ------------------------------- payments ------------------------------ */

    /// <summary>
    /// Records money received — UPI, cash or anything else. The bill's status
    /// and balance follow from this; neither is set by hand.
    /// </summary>
    [HttpPost("payments")]
    public async Task<ActionResult<InvoiceDto>> RecordPayment(
        RecordPaymentRequest req, CancellationToken ct)
    {
        var invoice = await Owned(req.InvoiceId, ct);
        if (invoice is null)
        {
            return NotFound();
        }
        if (invoice.Status == InvoiceStatus.Cancelled)
        {
            return BadRequest(new { error = "This bill was cancelled, so no money can be recorded against it." });
        }
        if (req.Amount <= 0)
        {
            return BadRequest(new { error = "Enter an amount greater than zero." });
        }
        if (!Enum.TryParse<PaymentMethod>(req.Method, ignoreCase: true, out var method))
        {
            return BadRequest(new { error = "Unknown payment method." });
        }

        // Overpaying is almost always a typo, and quietly accepting it leaves a
        // negative balance nobody can explain later.
        var balance = Balance(invoice);
        if (req.Amount > balance)
        {
            return BadRequest(new
            {
                error = $"That is more than the {balance:0.00} still due. Check the amount."
            });
        }

        var payment = new Payment
        {
            InvoiceId = invoice.Id,
            Amount = req.Amount,
            Method = method,
            Reference = Clean(req.Reference),
            ReceivedOn = req.ReceivedOn ?? DateOnly.FromDateTime(DateTime.UtcNow)
        };

        // Added through the set, not the navigation collection: the key is
        // assigned in the entity's own initialiser, so a row reached only
        // through the collection is taken for an existing one and updated.
        // Tracking usually fixes up the collection for us — the guard is there
        // so the receipt is never counted twice when it does.
        db.Payments.Add(payment);
        if (invoice.Payments.All(p => p.Id != payment.Id))
        {
            invoice.Payments.Add(payment);
        }

        Restate(invoice);
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(i => i.Id == invoice.Id, ct);
        return Ok(ToDto(saved, (await BedLabelsAsync([saved], ct)).GetValueOrDefault(saved.BedId ?? 0)));
    }

    /// <summary>Undoes a receipt entered by mistake.</summary>
    [HttpPost("payments/remove")]
    public async Task<ActionResult<InvoiceDto>> RemovePayment(
        RemovePaymentRequest req, CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        var invoice = await Full.FirstOrDefaultAsync(
            i => i.Payments.Any(p => p.Id == req.PaymentId), ct);

        if (invoice is null)
        {
            return NotFound();
        }
        if (!IsSuperAdmin && invoice.BusinessId != businessId)
        {
            return Forbid();
        }

        var payment = invoice.Payments.First(p => p.Id == req.PaymentId);
        db.Payments.Remove(payment);
        invoice.Payments.Remove(payment);
        Restate(invoice);
        await db.SaveChangesAsync(ct);

        var saved = await Full.AsNoTracking().FirstAsync(i => i.Id == invoice.Id, ct);
        return Ok(ToDto(saved, (await BedLabelsAsync([saved], ct)).GetValueOrDefault(saved.BedId ?? 0)));
    }

    /* -------------------------------- helpers ------------------------------ */

    private async Task<Invoice?> Owned(Guid id, CancellationToken ct)
    {
        var businessId = await MyBusiness(ct);
        var row = await Full.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (row is null)
        {
            return null;
        }
        return !IsSuperAdmin && row.BusinessId != businessId ? null : row;
    }

    /// <summary>EH-0001, EH-0002 — sequential within one business.</summary>
    private async Task<string> NextNumberAsync(Guid businessId, CancellationToken ct)
    {
        var used = await db.Invoices
            .Where(i => i.BusinessId == businessId)
            .Select(i => i.Number)
            .ToListAsync(ct);

        var highest = used
            .Select(n => int.TryParse(n.AsSpan(n.LastIndexOf('-') + 1), out var v) ? v : 0)
            .DefaultIfEmpty(0)
            .Max();

        return $"EH-{highest + 1:0000}";
    }

    /// <summary>Returns an error message, or null when every line is usable.</summary>
    private static string? AddLines(Invoice invoice, List<CreateInvoiceLineRequest> lines)
    {
        var order = 0;
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line.Description))
            {
                return "Every line needs a description.";
            }
            if (line.Quantity <= 0)
            {
                return $"\"{line.Description.Trim()}\" needs a quantity greater than zero.";
            }
            if (line.Rate < 0)
            {
                return $"\"{line.Description.Trim()}\" cannot have a negative rate.";
            }

            invoice.Lines.Add(new InvoiceLine
            {
                Description = line.Description.Trim(),
                Quantity = line.Quantity,
                Unit = Clean(line.Unit),
                Rate = line.Rate,
                SortOrder = order++
            });
        }
        return null;
    }

    private static decimal Subtotal(Invoice i) => i.Lines.Sum(l => l.Quantity * l.Rate);

    private static decimal Taxable(Invoice i) => Math.Max(0, Subtotal(i) - i.Discount);

    private static decimal Tax(Invoice i) => Math.Round(Taxable(i) * i.TaxPercent / 100m, 2);

    private static decimal Total(Invoice i) => Taxable(i) + Tax(i);

    private static decimal Paid(Invoice i) => i.Payments.Sum(p => p.Amount);

    private static decimal Balance(Invoice i) => Total(i) - Paid(i);

    /// <summary>
    /// Puts the status back in step with the money. Draft and Cancelled are
    /// decisions the owner made, so they are left alone.
    /// </summary>
    private static void Restate(Invoice i)
    {
        i.UpdatedAt = DateTimeOffset.UtcNow;

        if (i.Status is InvoiceStatus.Draft or InvoiceStatus.Cancelled)
        {
            return;
        }

        var paid = Paid(i);
        i.Status = paid <= 0
            ? InvoiceStatus.Open
            : paid >= Total(i)
                ? InvoiceStatus.Paid
                : InvoiceStatus.PartlyPaid;
    }

    private static string? Clean(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>
    /// Keeps digits and a leading +, so "+91 98490 22002" and "9849022002"
    /// both end up in a shape WhatsApp will accept.
    /// </summary>
    private static string? NormalisePhone(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        var plus = trimmed.StartsWith('+');
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());

        return digits.Length < 10 ? null : (plus ? "+" : "") + digits;
    }

    private static string Label(PaymentMethod m) => m switch
    {
        PaymentMethod.Upi => "UPI",
        PaymentMethod.Cash => "Cash",
        PaymentMethod.BankTransfer => "Bank transfer",
        PaymentMethod.Card => "Card",
        PaymentMethod.Cheque => "Cheque",
        _ => m.ToString()
    };

    private static InvoiceDto ToDto(Invoice i, string? roomLabel = null) => new(
        i.Id,
        i.Number,
        i.CustomerName,
        i.CustomerPhone,
        i.CustomerEmail,
        i.CustomerAddress,
        i.LeadRecipientId,
        i.PropertyId,
        i.RoomId,
        i.BedId,
        roomLabel,
        i.Note,
        i.IssuedOn,
        i.DueOn,
        i.TaxPercent,
        i.Discount,
        i.Status.ToString().ToLowerInvariant(),
        Subtotal(i),
        Tax(i),
        Total(i),
        Paid(i),
        Balance(i),
        i.Lines.OrderBy(l => l.SortOrder)
            .Select(l => new InvoiceLineDto(l.Id, l.Description, l.Quantity, l.Unit, l.Rate,
                l.Quantity * l.Rate))
            .ToList(),
        i.Payments.OrderByDescending(p => p.ReceivedOn).ThenByDescending(p => p.CreatedAt)
            .Select(p => new PaymentDto(p.Id, p.Amount, p.Method.ToString().ToLowerInvariant(),
                p.Reference, p.ReceivedOn, p.CreatedAt))
            .ToList(),
        i.Business?.TradeName ?? "",
        i.Business?.Phone,
        i.CreatedAt);
}

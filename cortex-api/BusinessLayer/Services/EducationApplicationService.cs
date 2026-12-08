using System.Globalization;
using System.Security.Cryptography;
using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Admission applications.
///
/// A parent or student fills the application in steps, as a draft, and
/// submits it. The institute moves it along — under review, shortlisted,
/// interview, selected — or declines it with a reason. A selected student
/// pays the registration fee straight to the institute, as with any advance
/// on CorHub, and uploads the receipt; the student is admitted, and the bill
/// raised, only when the institute says the money has arrived. An admission
/// should not rest on an unchecked receipt.
/// </summary>
public class EducationApplicationService(
    EstateHubContext db,
    PushQueue push,
    IMediaService media,
    IRoomBookingService payouts)
{
    private const int MaxDocuments = 10;
    private const int MaxOpenDrafts = 10;

    /// <summary>The stages an institute moves an application through, in order.</summary>
    private static readonly string[] Stages = ["submitted", "review", "shortlisted", "interview", "selected"];

    private static readonly string[] DocumentKinds = ["photo", "marks", "id", "transfer", "other"];

    private static readonly TimeSpan Ist = TimeSpan.FromHours(5.5);

    /* --------------------------------- reading ----------------------------- */

    /// <summary>Everything this person has applied for, drafts included, newest first.</summary>
    public async Task<List<EducationApplicationDto>> MineAsync(Guid accountId, CancellationToken ct)
    {
        var rows = await db.EducationApplications.AsNoTracking()
            .Where(a => a.AccountId == accountId)
            .OrderByDescending(a => a.UpdatedAt)
            .Take(100)
            .ToListAsync(ct);
        return await ToDtosAsync(rows, forOwner: false, ct);
    }

    /// <summary>One application, for its applicant.</summary>
    public async Task<EducationApplicationDto?> GetAsync(Guid accountId, Guid id, CancellationToken ct)
    {
        var row = await db.EducationApplications.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id && a.AccountId == accountId, ct);
        return row is null ? null : (await ToDtosAsync([row], forOwner: false, ct))[0];
    }

    /// <summary>What has been submitted to an institute. Drafts are the applicant's own business.</summary>
    public async Task<List<EducationApplicationDto>> ForBusinessAsync(Guid businessId, CancellationToken ct)
    {
        var rows = await db.EducationApplications.AsNoTracking()
            .Where(a => a.BusinessId == businessId && a.Status != "draft")
            .OrderByDescending(a => a.UpdatedAt)
            .Take(500)
            .ToListAsync(ct);
        return await ToDtosAsync(rows, forOwner: true, ct);
    }

    /// <summary>Every submitted application on CorHub, for the Super Admin to look things up. Read-only.</summary>
    public async Task<List<EducationApplicationDto>> AdminListAsync(string? search, CancellationToken ct)
    {
        var rows = db.EducationApplications.AsNoTracking().Where(a => a.Status != "draft");

        var word = Clean(search, 80);
        if (word is not null)
        {
            var businessIds = await db.Businesses.AsNoTracking()
                .Where(b => b.TradeName.Contains(word))
                .Select(b => b.Id)
                .ToListAsync(ct);
            rows = rows.Where(a =>
                businessIds.Contains(a.BusinessId)
                || (a.StudentName != null && a.StudentName.Contains(word))
                || a.CourseName.Contains(word)
                || (a.PayRef != null && a.PayRef.Contains(word)));
        }

        var list = await rows.OrderByDescending(a => a.UpdatedAt).Take(500).ToListAsync(ct);
        var dtos = await ToDtosAsync(list, forOwner: true, ct);

        var accountIds = list.Select(a => a.AccountId).Distinct().ToList();
        var emails = await db.Accounts.AsNoTracking()
            .Where(a => accountIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.Email, ct);

        return dtos
            .Select((d, i) => d with { ApplicantEmail = emails.GetValueOrDefault(list[i].AccountId) })
            .ToList();
    }

    /* ------------------------------ the applicant -------------------------- */

    /// <summary>Starts a draft, or saves one that was started. Nothing is checked strictly until it is submitted.</summary>
    public async Task<Result<EducationApplicationDto>> SaveAsync(
        Guid accountId, SaveApplicationRequest req, CancellationToken ct)
    {
        EducationApplication? row;
        if (req.Id is not null)
        {
            row = await db.EducationApplications.FirstOrDefaultAsync(a => a.Id == req.Id && a.AccountId == accountId, ct);
            if (row is null)
            {
                return Result<EducationApplicationDto>.NotFound("That application no longer exists.");
            }
            if (row.Status != "draft")
            {
                return Result<EducationApplicationDto>.Invalid("This application has been submitted and can no longer be changed.");
            }
        }
        else
        {
            row = null;
        }

        var businessId = row?.BusinessId ?? req.BusinessId;
        var open = await OpenForApplicationsAsync(businessId, accountId, ct);
        if (open.Problem is not null)
        {
            return Result<EducationApplicationDto>.Invalid(open.Problem);
        }

        var courseId = req.CourseId ?? row?.CourseId;
        var course = courseId is null
            ? null
            : await db.EducationCourses.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == courseId && c.BusinessId == businessId && c.IsActive, ct);
        if (course is null)
        {
            return Result<EducationApplicationDto>.Invalid("Choose the course you are applying for.");
        }
        if (Closed(course) is { } closed)
        {
            return Result<EducationApplicationDto>.Invalid(closed);
        }

        // One live application per course. A draft for it is simply carried on with.
        var others = await db.EducationApplications
            .Where(a => a.AccountId == accountId
                        && a.BusinessId == businessId
                        && a.CourseId == course.Id
                        && a.Status != "rejected"
                        && a.Status != "withdrawn")
            .ToListAsync(ct);
        var clash = others.FirstOrDefault(a => a.Id != row?.Id);
        if (clash is not null)
        {
            if (clash.Status != "draft")
            {
                return Result<EducationApplicationDto>.Invalid(
                    $"You have already applied for {course.Name}. It is under My Education.");
            }
            if (row is null)
            {
                row = clash;
            }
            else
            {
                return Result<EducationApplicationDto>.Invalid(
                    $"You already have a draft for {course.Name}. Carry on with that one.");
            }
        }

        if (row is null)
        {
            var drafts = await db.EducationApplications.CountAsync(a => a.AccountId == accountId && a.Status == "draft", ct);
            if (drafts >= MaxOpenDrafts)
            {
                return Result<EducationApplicationDto>.Invalid(
                    "You have several unfinished applications. Submit or delete one before starting another.");
            }

            row = new EducationApplication { BusinessId = businessId, AccountId = accountId };
            db.EducationApplications.Add(row);
            db.EducationApplicationEvents.Add(new EducationApplicationEvent
            {
                ApplicationId = row.Id, Status = "draft", By = "applicant"
            });
        }

        DateOnly? born = null;
        if (!string.IsNullOrWhiteSpace(req.DateOfBirth))
        {
            if (!DateOnly.TryParseExact(req.DateOfBirth.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed))
            {
                return Result<EducationApplicationDto>.Invalid("Enter the date of birth as a date.");
            }
            born = parsed;
        }

        var thisYear = DateTime.UtcNow.Year;
        if (req.YearOfPassing is not null && (req.YearOfPassing < 1950 || req.YearOfPassing > thisYear + 1))
        {
            return Result<EducationApplicationDto>.Invalid($"Enter the year of passing, from 1950 to {thisYear + 1}.");
        }

        var gender = Clean(req.Gender, 16)?.ToLowerInvariant();

        row.CourseId = course.Id;
        row.CourseName = course.Name;
        row.StudentName = Clean(req.StudentName, 120);
        row.DateOfBirth = born;
        row.Gender = gender is "male" or "female" or "other" ? gender : null;
        row.Phone = Clean(req.Phone, 24);
        row.Email = Clean(req.Email, 256);
        row.Address = Clean(req.Address, 400);
        row.ParentName = Clean(req.ParentName, 120);
        row.ParentRelation = Clean(req.ParentRelation, 40);
        row.ParentPhone = Clean(req.ParentPhone, 24);
        row.ParentOccupation = Clean(req.ParentOccupation, 120);
        row.Qualification = Clean(req.Qualification, 160);
        row.PreviousInstitution = Clean(req.PreviousInstitution, 200);
        row.Board = Clean(req.Board, 80);
        row.Marks = Clean(req.Marks, 40);
        row.YearOfPassing = req.YearOfPassing;
        row.Statement = Clean(req.Statement, 1000);
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return Result<EducationApplicationDto>.Success(await OneAsync(row, forOwner: false, ct));
    }

    /// <summary>Attaches the photo, a marks memo or another document to an application.</summary>
    public async Task<Result<EducationApplicationDto>> AddDocumentAsync(
        Guid accountId, Guid id, string? kind, byte[] bytes, string fileName, string contentType, CancellationToken ct)
    {
        var row = await db.EducationApplications.FirstOrDefaultAsync(a => a.Id == id && a.AccountId == accountId, ct);
        if (row is null)
        {
            return Result<EducationApplicationDto>.NotFound("That application no longer exists.");
        }
        // Until a decision is near, a missing document can still be added — institutes often ask for one.
        if (row.Status is not ("draft" or "submitted" or "review" or "shortlisted" or "interview"))
        {
            return Result<EducationApplicationDto>.Invalid("Documents can no longer be added to this application.");
        }

        var what = (kind ?? "").Trim().ToLowerInvariant();
        if (!DocumentKinds.Contains(what))
        {
            what = "other";
        }
        if (bytes.Length == 0)
        {
            return Result<EducationApplicationDto>.Invalid("Choose a file to upload.");
        }
        if (what == "photo" && !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return Result<EducationApplicationDto>.Invalid("The photo has to be a picture — JPG or PNG.");
        }

        var existing = await db.EducationApplicationDocuments.Where(d => d.ApplicationId == id).ToListAsync(ct);
        // There is one photo: a new one takes the old one's place.
        var replaced = what == "photo" ? existing.Where(d => d.Kind == "photo").ToList() : [];
        if (existing.Count - replaced.Count >= MaxDocuments)
        {
            return Result<EducationApplicationDto>.Invalid($"Up to {MaxDocuments} files can be attached. Remove one first.");
        }

        var saved = await media.SaveAsync(
            new UploadedFile(fileName, contentType, bytes.Length, new MemoryStream(bytes)),
            "document", null, accountId, ct);
        if (!saved.Ok || saved.Value is null)
        {
            return Result<EducationApplicationDto>.Invalid(saved.Error ?? "The file could not be saved. Try again.");
        }

        db.EducationApplicationDocuments.RemoveRange(replaced);
        db.EducationApplicationDocuments.Add(new EducationApplicationDocument
        {
            ApplicationId = id,
            Kind = what,
            Name = Clean(Path.GetFileName(fileName), 160) ?? "document",
            Url = saved.Value.Url
        });
        if (what == "photo")
        {
            row.PhotoUrl = saved.Value.Url;
        }
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return Result<EducationApplicationDto>.Success(await OneAsync(row, forOwner: false, ct));
    }

    public async Task<Result<EducationApplicationDto>> RemoveDocumentAsync(
        Guid accountId, Guid id, Guid documentId, CancellationToken ct)
    {
        var row = await db.EducationApplications.FirstOrDefaultAsync(a => a.Id == id && a.AccountId == accountId, ct);
        if (row is null)
        {
            return Result<EducationApplicationDto>.NotFound("That application no longer exists.");
        }
        if (row.Status != "draft")
        {
            return Result<EducationApplicationDto>.Invalid("A document cannot be taken off an application that has been submitted.");
        }

        var doc = await db.EducationApplicationDocuments
            .FirstOrDefaultAsync(d => d.Id == documentId && d.ApplicationId == id, ct);
        if (doc is not null)
        {
            db.EducationApplicationDocuments.Remove(doc);
            if (doc.Kind == "photo")
            {
                row.PhotoUrl = null;
            }
            row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }

        return Result<EducationApplicationDto>.Success(await OneAsync(row, forOwner: false, ct));
    }

    /// <summary>Sends the finished draft to the institute. This is where everything is checked.</summary>
    public async Task<Result<EducationApplicationDto>> SubmitAsync(Guid accountId, Guid id, CancellationToken ct)
    {
        var row = await db.EducationApplications.FirstOrDefaultAsync(a => a.Id == id && a.AccountId == accountId, ct);
        if (row is null)
        {
            return Result<EducationApplicationDto>.NotFound("That application no longer exists.");
        }
        if (row.Status != "draft")
        {
            return Result<EducationApplicationDto>.Invalid("This application has already been submitted.");
        }

        var open = await OpenForApplicationsAsync(row.BusinessId, accountId, ct);
        if (open.Problem is not null)
        {
            return Result<EducationApplicationDto>.Invalid(open.Problem);
        }

        var course = await db.EducationCourses.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == row.CourseId && c.BusinessId == row.BusinessId && c.IsActive, ct);
        if (course is null)
        {
            return Result<EducationApplicationDto>.Invalid("That course is no longer offered. Choose another.");
        }
        if (Closed(course) is { } closed)
        {
            return Result<EducationApplicationDto>.Invalid(closed);
        }

        if (row.StudentName is null || row.StudentName.Length < 2)
        {
            return Result<EducationApplicationDto>.Invalid("Enter the student's name.");
        }
        if (row.DateOfBirth is null)
        {
            return Result<EducationApplicationDto>.Invalid("Enter the student's date of birth.");
        }

        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(Ist).DateTime);
        var age = today.Year - row.DateOfBirth.Value.Year - (today < row.DateOfBirth.Value.AddYears(today.Year - row.DateOfBirth.Value.Year) ? 1 : 0);
        if (age is < 2 or > 80)
        {
            return Result<EducationApplicationDto>.Invalid("Check the date of birth — the age does not look right.");
        }

        var phone = row.Phone ?? row.ParentPhone;
        if (phone is null || phone.Count(char.IsDigit) < 6)
        {
            return Result<EducationApplicationDto>.Invalid("Enter a phone number the institute can reach you on.");
        }
        if (row.Address is null || row.Address.Length < 8)
        {
            return Result<EducationApplicationDto>.Invalid("Enter the student's address.");
        }
        // A child cannot apply alone: somebody has to answer for the application.
        if (age < 18 && (row.ParentName is null || row.ParentName.Length < 2))
        {
            return Result<EducationApplicationDto>.Invalid("Enter the parent's or guardian's name — the student is under 18.");
        }
        if (row.Qualification is null)
        {
            return Result<EducationApplicationDto>.Invalid("Enter the last class or qualification the student completed.");
        }

        var now = DateTimeOffset.UtcNow;
        var last = await db.EducationApplications
            .Where(a => a.BusinessId == row.BusinessId)
            .Select(a => a.Number)
            .MaxAsync(ct);

        row.Status = "submitted";
        row.Number = (last ?? 0) + 1;
        row.CourseName = course.Name;
        row.RegistrationFee = course.RegistrationFee is > 0 ? course.RegistrationFee : null;
        row.SubmittedAt = now;
        row.UpdatedAt = now;
        Record(row, "submitted", "applicant", null);

        // An enquiry that became an application has done its job.
        var leads = await db.LeadRecipients
            .Where(r => r.BusinessId == row.BusinessId
                        && r.Lead!.CustomerId == accountId
                        && r.Status != LeadStatus.Won
                        && r.Status != LeadStatus.Lost)
            .ToListAsync(ct);
        foreach (var lead in leads)
        {
            lead.Status = LeadStatus.Won;
            lead.RespondedAt ??= now;
            lead.ClosedAt = now;
            lead.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);

        push.Enqueue(new PushNote(
            open.OwnerId,
            $"New application: {course.Name}",
            PushQueue.Preview($"{row.StudentName} has applied for {course.Name}. Open Applications to look at it."),
            "/owner/education/applications",
            $"application-{row.Id}"));

        return Result<EducationApplicationDto>.Success(await OneAsync(row, forOwner: false, ct));
    }

    /// <summary>The applicant steps back, any time before being admitted.</summary>
    public async Task<Result<EducationApplicationDto>> WithdrawAsync(Guid accountId, Guid id, CancellationToken ct)
    {
        var row = await db.EducationApplications.FirstOrDefaultAsync(a => a.Id == id && a.AccountId == accountId, ct);
        if (row is null)
        {
            return Result<EducationApplicationDto>.NotFound("That application no longer exists.");
        }
        if (row.Status is "draft")
        {
            return Result<EducationApplicationDto>.Invalid("This is still a draft. Delete it instead.");
        }
        if (row.Status is "admitted" or "rejected" or "withdrawn")
        {
            return Result<EducationApplicationDto>.Invalid("This application is already closed.");
        }
        if (row.Status == "paid")
        {
            return Result<EducationApplicationDto>.Invalid(
                "You have reported the registration fee as paid. Speak to the institute about withdrawing and the refund.");
        }

        row.Status = "withdrawn";
        row.UpdatedAt = DateTimeOffset.UtcNow;
        Record(row, "withdrawn", "applicant", null);
        await db.SaveChangesAsync(ct);

        var ownerId = await OwnerOfAsync(row.BusinessId, ct);
        if (ownerId is not null)
        {
            push.Enqueue(new PushNote(
                ownerId.Value,
                $"Application withdrawn: {row.CourseName}",
                PushQueue.Preview($"{row.StudentName} has withdrawn the application for {row.CourseName}."),
                "/owner/education/applications",
                $"application-{row.Id}"));
        }

        return Result<EducationApplicationDto>.Success(await OneAsync(row, forOwner: false, ct));
    }

    /// <summary>Throws away a draft that was never submitted.</summary>
    public async Task<string?> RemoveDraftAsync(Guid accountId, Guid id, CancellationToken ct)
    {
        var row = await db.EducationApplications.FirstOrDefaultAsync(a => a.Id == id && a.AccountId == accountId, ct);
        if (row is null)
        {
            return "That application no longer exists.";
        }
        if (row.Status != "draft")
        {
            return "Only a draft can be deleted. Withdraw the application instead.";
        }

        db.EducationApplicationDocuments.RemoveRange(
            await db.EducationApplicationDocuments.Where(d => d.ApplicationId == id).ToListAsync(ct));
        db.EducationApplicationEvents.RemoveRange(
            await db.EducationApplicationEvents.Where(e => e.ApplicationId == id).ToListAsync(ct));
        db.EducationApplications.Remove(row);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /* ---------------------------- the registration fee --------------------- */

    /// <summary>How much is due and where to send it — the institute's own UPI ID or bank account.</summary>
    public async Task<Result<ApplicationFeeInfoDto>> FeeInfoAsync(Guid accountId, Guid id, CancellationToken ct)
    {
        var row = await db.EducationApplications.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id && a.AccountId == accountId, ct);
        if (row is null)
        {
            return Result<ApplicationFeeInfoDto>.NotFound("That application no longer exists.");
        }

        var name = await NameOfAsync(row.BusinessId, ct) ?? "";
        var payee = PayoutDto.Hidden;

        // Paid through CorHub's Razorpay: the institute's UPI details are only
        // needed for CorHub to pay them, not for the student to pay.
        var reason = FeeBlocked(row, name);

        return Result<ApplicationFeeInfoDto>.Success(new ApplicationFeeInfoDto(
            row.Id, row.CourseName, name, row.RegistrationFee ?? 0, payee, reason is null, reason));
    }

    /// <summary>
    /// The transaction id and the receipt, after paying the institute directly.
    /// The application waits as "paid" until the institute confirms the money.
    /// </summary>
    public async Task<Result<EducationApplicationDto>> PayAsync(
        Guid accountId, Guid id, string method, string reference,
        byte[] receipt, string fileName, string contentType, CancellationToken ct)
    {
        var row = await db.EducationApplications.FirstOrDefaultAsync(a => a.Id == id && a.AccountId == accountId, ct);
        if (row is null)
        {
            return Result<EducationApplicationDto>.NotFound("That application no longer exists.");
        }

        var name = await NameOfAsync(row.BusinessId, ct) ?? "The institute";
        if (FeeBlocked(row, name) is { } blocked)
        {
            return Result<EducationApplicationDto>.Invalid(blocked);
        }

        var how = (method ?? "").Trim().ToLowerInvariant();
        if (how is not ("upi" or "bank"))
        {
            return Result<EducationApplicationDto>.Invalid("Say whether you paid by UPI or by bank transfer.");
        }

        var txn = TransactionIds.Normalise(reference);
        if (txn is null)
        {
            return Result<EducationApplicationDto>.Invalid("Enter the transaction ID of your payment.");
        }
        if (TransactionIds.FormatProblem(txn, upi: how == "upi") is { } shape)
        {
            return Result<EducationApplicationDto>.Invalid(shape);
        }
        if (TransactionIds.LooksMadeUp(txn))
        {
            return Result<EducationApplicationDto>.Invalid(TransactionIds.MadeUpMessage);
        }
        if (await TransactionIds.AlreadyUsedAsync(db, txn, ct))
        {
            return Result<EducationApplicationDto>.Invalid(TransactionIds.UsedMessage);
        }
        if (receipt.Length == 0)
        {
            return Result<EducationApplicationDto>.Invalid("Upload the screenshot of your payment receipt.");
        }

        // One receipt, one payment — here or on any booking.
        var hash = Convert.ToHexString(SHA256.HashData(receipt));
        if (await db.EducationApplications.AnyAsync(a => a.ReceiptHash == hash, ct)
            || await db.ServiceBookings.AnyAsync(b => b.AdvanceReceiptHash == hash, ct))
        {
            return Result<EducationApplicationDto>.Invalid(
                "This receipt has already been used for a payment. Upload the receipt of this payment.");
        }

        var saved = await media.SaveAsync(
            new UploadedFile(fileName, contentType, receipt.Length, new MemoryStream(receipt)),
            "receipt", null, accountId, ct);
        if (!saved.Ok || saved.Value is null)
        {
            return Result<EducationApplicationDto>.Invalid(saved.Error ?? "The receipt could not be saved. Try again.");
        }

        var now = DateTimeOffset.UtcNow;
        row.Status = "paid";
        row.PayMethod = how;
        row.PayRef = txn;
        row.ReceiptUrl = saved.Value.Url;
        row.ReceiptHash = hash;
        row.PaidAt = now;
        row.OwnerNote = null;
        row.UpdatedAt = now;
        Record(row, "paid", "applicant", $"Registration fee of ₹{row.RegistrationFee:N0} reported paid, transaction {txn}.");
        await db.SaveChangesAsync(ct);

        var ownerId = await OwnerOfAsync(row.BusinessId, ct);
        if (ownerId is not null)
        {
            push.Enqueue(new PushNote(
                ownerId.Value,
                $"Registration fee paid: ₹{row.RegistrationFee:N0}",
                PushQueue.Preview(
                    $"{row.StudentName} reports transaction {txn} for {row.CourseName}. Check the money has reached you, then confirm the admission."),
                "/owner/education/applications",
                $"application-{row.Id}"));
        }

        return Result<EducationApplicationDto>.Success(await OneAsync(row, forOwner: false, ct));
    }

    /// <summary>What the registration fee is, if it can be paid now. Asked before the Razorpay checkout opens.</summary>
    public async Task<Result<OwnerChargeQuote>> FeeQuoteAsync(Guid accountId, Guid id, CancellationToken ct)
    {
        var row = await db.EducationApplications.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id && a.AccountId == accountId, ct);
        if (row is null)
        {
            return Result<OwnerChargeQuote>.NotFound("That application no longer exists.");
        }
        var name = await NameOfAsync(row.BusinessId, ct) ?? "The institute";
        if (FeeBlocked(row, name) is { } blocked)
        {
            return Result<OwnerChargeQuote>.Invalid(blocked);
        }
        return Result<OwnerChargeQuote>.Success(new OwnerChargeQuote(
            row.BusinessId, row.RegistrationFee!.Value, $"Registration fee — {row.CourseName}"));
    }

    /// <summary>
    /// Marks the fee paid once Razorpay has confirmed it. The institute then
    /// admits the student as before — the money itself is already certain.
    /// </summary>
    public async Task<Result<EducationApplicationDto>> MarkFeePaidOnlineAsync(
        Guid accountId, Guid id, string razorpayRef, CancellationToken ct)
    {
        var row = await db.EducationApplications.FirstOrDefaultAsync(a => a.Id == id && a.AccountId == accountId, ct);
        if (row is null)
        {
            return Result<EducationApplicationDto>.NotFound("That application no longer exists.");
        }
        if (row.Status == "paid" && row.PayRef == razorpayRef)
        {
            return Result<EducationApplicationDto>.Success(await OneAsync(row, forOwner: false, ct));
        }

        var now = DateTimeOffset.UtcNow;
        row.Status = "paid";
        row.PayMethod = "razorpay";
        row.PayRef = razorpayRef;
        row.PaidAt = now;
        row.OwnerNote = null;
        row.UpdatedAt = now;
        Record(row, "paid", "applicant", $"Registration fee of ₹{row.RegistrationFee:N0} paid online through CorHub (Razorpay {razorpayRef}).");
        await db.SaveChangesAsync(ct);

        var ownerId = await OwnerOfAsync(row.BusinessId, ct);
        if (ownerId is not null)
        {
            push.Enqueue(new PushNote(
                ownerId.Value,
                $"Registration fee paid: ₹{row.RegistrationFee:N0}",
                PushQueue.Preview(
                    $"{row.StudentName} paid online through CorHub for {row.CourseName}. Confirm the admission — CorHub sends you the money."),
                "/owner/education/applications",
                $"application-{row.Id}"));
        }

        return Result<EducationApplicationDto>.Success(await OneAsync(row, forOwner: false, ct));
    }

    /// <summary>Why the fee cannot be paid right now, or null when it can.</summary>
    private static string? FeeBlocked(EducationApplication row, string institute) => row switch
    {
        { Status: "paid" } => "You have already reported this payment. The institute is checking it.",
        { Status: "admitted" } => "This application is complete — the student is admitted.",
        { Status: not "selected" } => $"The registration fee is paid once {institute} selects the student.",
        { RegistrationFee: null or <= 0 } => "There is no registration fee to pay for this course.",
        _ => null
    };

    /* -------------------------------- the institute ------------------------ */

    /// <summary>Moves an application along, or declines it. An application only moves forward.</summary>
    public async Task<Result<EducationApplicationDto>> SetStatusAsync(
        Guid businessId, ApplicationStatusRequest req, CancellationToken ct)
    {
        var row = await db.EducationApplications.FirstOrDefaultAsync(a => a.Id == req.Id && a.BusinessId == businessId, ct);
        if (row is null || row.Status == "draft")
        {
            return Result<EducationApplicationDto>.NotFound("That application no longer exists.");
        }

        var to = (req.Status ?? "").Trim().ToLowerInvariant();
        var note = Clean(req.Note, 400);
        var from = Array.IndexOf(Stages, row.Status);

        if (row.Status is "admitted" or "rejected" or "withdrawn")
        {
            return Result<EducationApplicationDto>.Invalid("This application is closed and cannot be changed.");
        }
        if (row.Status == "paid")
        {
            return Result<EducationApplicationDto>.Invalid(
                "The registration fee has been reported paid. Say whether it has arrived first.");
        }

        var name = await NameOfAsync(businessId, ct) ?? "The institute";
        var now = DateTimeOffset.UtcNow;
        string title, body;

        switch (to)
        {
            case "rejected":
                if (note is null || note.Length < 5)
                {
                    return Result<EducationApplicationDto>.Invalid("Say why, in a line. The applicant is told.");
                }
                title = $"Application not successful: {row.CourseName}";
                body = $"{name}: {note}";
                break;

            case "admitted":
                if (row.Status != "selected")
                {
                    return Result<EducationApplicationDto>.Invalid("Select the student first.");
                }
                if (row.RegistrationFee is > 0)
                {
                    return Result<EducationApplicationDto>.Invalid(
                        "This course has a registration fee. Use \"Fee received\" once the student has paid.");
                }
                title = $"Admitted: {row.CourseName}";
                body = $"{name} has admitted {row.StudentName}. {note}".Trim();
                break;

            case "interview":
                if (from < 0 || from > Array.IndexOf(Stages, "interview"))
                {
                    return Result<EducationApplicationDto>.Invalid("An interview cannot be set at this stage.");
                }
                if (req.InterviewAt is null || req.InterviewAt <= now)
                {
                    return Result<EducationApplicationDto>.Invalid("Choose the day and time of the interview.");
                }
                if (req.InterviewAt > now.AddDays(180))
                {
                    return Result<EducationApplicationDto>.Invalid("Choose a day within the next six months.");
                }
                row.InterviewAt = req.InterviewAt;
                row.InterviewNote = note;
                row.InterviewReminderSentAt = null;
                title = $"Interview: {row.CourseName}";
                body = $"{name} has called {row.StudentName} on {When(req.InterviewAt.Value)}. {note}".Trim();
                break;

            case "review" or "shortlisted" or "selected":
                // The same stage again, or an earlier one, is not a move.
                if (from < 0 || Array.IndexOf(Stages, to) <= from)
                {
                    return Result<EducationApplicationDto>.Invalid("An application can only be moved forward.");
                }
                (title, body) = to switch
                {
                    "review" => ($"Under review: {row.CourseName}", $"{name} is looking at your application."),
                    "shortlisted" => ($"Shortlisted: {row.CourseName}", $"{name} has shortlisted {row.StudentName}."),
                    _ => ($"Selected: {row.CourseName}", row.RegistrationFee is > 0
                        ? $"{name} has selected {row.StudentName}. Pay the registration fee of ₹{row.RegistrationFee:N0} to confirm the seat."
                        : $"{name} has selected {row.StudentName}. They will confirm the admission.")
                };
                if (note is not null)
                {
                    body += " " + note;
                }
                break;

            default:
                return Result<EducationApplicationDto>.Invalid("Choose what to move the application to.");
        }

        row.Status = to;
        row.OwnerNote = note;
        row.UpdatedAt = now;
        Record(row, to, "institute", to == "interview" ? $"Interview on {When(row.InterviewAt!.Value)}. {note}".Trim() : note);
        await db.SaveChangesAsync(ct);

        push.Enqueue(new PushNote(row.AccountId, title, PushQueue.Preview(body), "/my-education?tab=applications", $"application-{row.Id}"));

        return Result<EducationApplicationDto>.Success(await OneAsync(row, forOwner: true, ct));
    }

    /// <summary>
    /// The institute says whether the registration fee has arrived. Yes admits
    /// the student and raises the bill. No sends the applicant back to pay
    /// again, with the reason. A fee taken at the counter is confirmed the same
    /// way, straight from "selected".
    /// </summary>
    public async Task<Result<EducationApplicationDto>> ConfirmPaymentAsync(
        Guid businessId, ApplicationPaymentRequest req, CancellationToken ct)
    {
        var row = await db.EducationApplications.FirstOrDefaultAsync(a => a.Id == req.Id && a.BusinessId == businessId, ct);
        if (row is null || row.Status == "draft")
        {
            return Result<EducationApplicationDto>.NotFound("That application no longer exists.");
        }
        if (row.RegistrationFee is null or <= 0)
        {
            return Result<EducationApplicationDto>.Invalid("This application has no registration fee.");
        }
        if (row.Status is not ("paid" or "selected"))
        {
            return Result<EducationApplicationDto>.Invalid("The fee is confirmed once the student is selected and has paid.");
        }

        var name = await NameOfAsync(businessId, ct) ?? "The institute";
        var note = Clean(req.Note, 300);
        var now = DateTimeOffset.UtcNow;
        var amount = row.RegistrationFee.Value;

        if (!req.Received)
        {
            if (row.Status != "paid")
            {
                return Result<EducationApplicationDto>.Invalid("No payment has been reported for this application.");
            }
            if (note is null || note.Length < 5)
            {
                return Result<EducationApplicationDto>.Invalid("Say what is wrong with the payment. The applicant is told.");
            }

            // The transaction id is let go, so a corrected one can be entered.
            row.Status = "selected";
            row.PayMethod = null;
            row.PayRef = null;
            row.ReceiptUrl = null;
            row.ReceiptHash = null;
            row.PaidAt = null;
            row.OwnerNote = note;
            row.UpdatedAt = now;
            Record(row, "selected", "institute", $"Payment not received: {note}");
            await db.SaveChangesAsync(ct);

            push.Enqueue(new PushNote(
                row.AccountId,
                $"Payment not received: {row.CourseName}",
                PushQueue.Preview($"{name} could not find your registration fee: {note} Pay again or call them."),
                "/my-education?tab=applications",
                $"application-{row.Id}"));

            return Result<EducationApplicationDto>.Success(await OneAsync(row, forOwner: true, ct));
        }

        // Paid at the counter: nothing was reported online, so it is recorded as cash.
        var cash = row.Status == "selected";
        var today = DateOnly.FromDateTime(now.ToOffset(Ist).DateTime);
        var method = cash ? PaymentMethod.Cash : row.PayMethod == "bank" ? PaymentMethod.BankTransfer : PaymentMethod.Upi;
        var how = cash ? "cash at the institute" : row.PayMethod == "bank" ? "bank transfer" : "UPI";

        var invoice = new Invoice
        {
            BusinessId = businessId,
            Number = await NextInvoiceNumberAsync(businessId, ct),
            CustomerName = Cap(row.ParentName ?? row.StudentName ?? "Applicant", 120)!,
            CustomerPhone = InvoicePhone(row.Phone ?? row.ParentPhone ?? ""),
            CustomerEmail = row.Email,
            CustomerAddress = Cap(row.Address, 400),
            Note = Cap(
                $"Registration fee for {row.StudentName}, {row.CourseName} (application {row.Number}). Paid by {how}"
                + (row.PayRef is null ? "." : $", transaction {row.PayRef}.")
                + " Raised when the institute confirmed the payment.", 600),
            IssuedOn = today,
            Status = InvoiceStatus.Paid
        };
        invoice.Lines.Add(new InvoiceLine
        {
            Description = Cap($"Registration fee — {row.CourseName}", 300)!,
            Quantity = 1,
            Rate = amount
        });
        invoice.Payments.Add(new Payment
        {
            Amount = amount,
            Method = method,
            Reference = row.PayRef,
            ReceivedOn = today
        });
        db.Invoices.Add(invoice);

        if (cash)
        {
            row.PayMethod = "cash";
            row.PaidAt = now;
        }
        row.Status = "admitted";
        row.PaymentConfirmedAt = now;
        row.InvoiceId = invoice.Id;
        row.OwnerNote = note;
        row.UpdatedAt = now;
        Record(row, "admitted", "institute", $"Registration fee of ₹{amount:N0} received ({how}). Bill {invoice.Number}. {note}".Trim());

        // The bill and the admission go in together, or neither does.
        await db.SaveChangesAsync(ct);

        push.Enqueue(new PushNote(
            row.AccountId,
            $"Admitted: {row.CourseName}",
            PushQueue.Preview($"{name} has received the registration fee and admitted {row.StudentName}. {note}".Trim()),
            "/my-education?tab=applications",
            $"application-{row.Id}"));

        return Result<EducationApplicationDto>.Success(await OneAsync(row, forOwner: true, ct));
    }

    /* ------------------------------- reminders ------------------------------ */

    /// <summary>
    /// The day before an interview, the applicant and the institute are both
    /// reminded. Called by the same background job that reminds about visits.
    /// </summary>
    public static async Task RemindInterviewsAsync(
        EstateHubContext db, PushQueue push, DateTimeOffset now, int hoursAhead, CancellationToken ct)
    {
        var until = now.AddHours(hoursAhead);
        var due = await db.EducationApplications
            .Where(a => a.Status == "interview"
                        && a.InterviewReminderSentAt == null
                        && a.InterviewAt != null
                        && a.InterviewAt > now
                        && a.InterviewAt <= until)
            .ToListAsync(ct);
        if (due.Count == 0)
        {
            return;
        }

        var businessIds = due.Select(a => a.BusinessId).Distinct().ToList();
        var businesses = await db.Businesses.AsNoTracking()
            .Where(b => businessIds.Contains(b.Id))
            .Select(b => new { b.Id, b.OwnerId, b.TradeName })
            .ToListAsync(ct);

        foreach (var a in due)
        {
            var business = businesses.FirstOrDefault(b => b.Id == a.BusinessId);
            var when = When(a.InterviewAt!.Value);

            push.Enqueue(new PushNote(
                a.AccountId,
                $"Interview tomorrow: {a.CourseName}",
                PushQueue.Preview($"{a.StudentName}'s interview at {business?.TradeName} is on {when}. {a.InterviewNote}".Trim()),
                "/my-education?tab=applications",
                $"application-{a.Id}"));

            if (business is not null)
            {
                push.Enqueue(new PushNote(
                    business.OwnerId,
                    $"Interview tomorrow: {a.StudentName}",
                    PushQueue.Preview($"{a.StudentName}, for {a.CourseName}, on {when}."),
                    "/owner/education/applications",
                    $"application-{a.Id}"));
            }

            a.InterviewReminderSentAt = now;
        }

        await db.SaveChangesAsync(ct);
    }

    /* --------------------------------- helpers ----------------------------- */

    private sealed record Opening(string? Problem, Guid OwnerId);

    /// <summary>
    /// Whether this institute takes applications from this person right now:
    /// published, its plan live, an institute rather than a tutor or
    /// consultant, admissions switched on — and not the applicant's own.
    /// </summary>
    private async Task<Opening> OpenForApplicationsAsync(Guid businessId, Guid accountId, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => new { b.OwnerId, b.TradeName })
            .FirstOrDefaultAsync(ct);
        var profile = await db.EducationProfiles.AsNoTracking()
            .Where(p => p.BusinessId == businessId)
            .Select(p => new { p.IsPublished, p.ProviderType, p.AdmissionOpen })
            .FirstOrDefaultAsync(ct);

        if (business is null || profile is null || !profile.IsPublished
            || !await OwnerVisibility.IsLiveAsync(db, businessId, ct))
        {
            return new Opening("That provider is not taking applications right now.", Guid.Empty);
        }
        if (business.OwnerId == accountId)
        {
            return new Opening("This is your own page.", Guid.Empty);
        }
        if (profile.ProviderType != EducationKinds.Institute)
        {
            return new Opening($"{business.TradeName} does not take admission applications. Book or enquire instead.", Guid.Empty);
        }
        if (!profile.AdmissionOpen)
        {
            return new Opening($"Admissions at {business.TradeName} are not open right now.", Guid.Empty);
        }

        return new Opening(null, business.OwnerId);
    }

    /// <summary>A course whose last date to apply has gone by.</summary>
    private static string? Closed(EducationCourse course)
    {
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(Ist).DateTime);
        return course.ApplicationDeadline is { } last && last < today
            ? $"Applications for {course.Name} closed on {last.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}."
            : null;
    }

    private void Record(EducationApplication row, string status, string by, string? note) =>
        db.EducationApplicationEvents.Add(new EducationApplicationEvent
        {
            ApplicationId = row.Id, Status = status, By = by, Note = Cap(note, 500)
        });

    private Task<string?> NameOfAsync(Guid businessId, CancellationToken ct) =>
        db.Businesses.AsNoTracking().Where(b => b.Id == businessId).Select(b => b.TradeName).FirstOrDefaultAsync(ct);

    private Task<Guid?> OwnerOfAsync(Guid businessId, CancellationToken ct) =>
        db.Businesses.AsNoTracking().Where(b => b.Id == businessId).Select(b => (Guid?)b.OwnerId).FirstOrDefaultAsync(ct);

    private async Task<string> NextInvoiceNumberAsync(Guid businessId, CancellationToken ct)
    {
        var used = await db.Invoices.Where(i => i.BusinessId == businessId).Select(i => i.Number).ToListAsync(ct);
        var highest = used
            .Select(n => int.TryParse(n.AsSpan(n.LastIndexOf('-') + 1), out var v) ? v : 0)
            .DefaultIfEmpty(0)
            .Max();
        return $"EH-{highest + 1:0000}";
    }

    private static string InvoicePhone(string raw)
    {
        var trimmed = raw.Trim();
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        return Cap((trimmed.StartsWith('+') ? "+" : "") + digits, 24)!;
    }

    private async Task<EducationApplicationDto> OneAsync(EducationApplication row, bool forOwner, CancellationToken ct) =>
        (await ToDtosAsync([row], forOwner, ct))[0];

    private async Task<List<EducationApplicationDto>> ToDtosAsync(
        List<EducationApplication> rows, bool forOwner, CancellationToken ct)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var ids = rows.Select(r => r.Id).ToList();
        var businessIds = rows.Select(r => r.BusinessId).Distinct().ToList();

        var names = await db.Businesses.AsNoTracking()
            .Where(b => businessIds.Contains(b.Id))
            .ToDictionaryAsync(b => b.Id, b => b.TradeName, ct);
        var documents = await db.EducationApplicationDocuments.AsNoTracking()
            .Where(d => ids.Contains(d.ApplicationId))
            .OrderBy(d => d.CreatedAt)
            .ToListAsync(ct);
        var events = await db.EducationApplicationEvents.AsNoTracking()
            .Where(e => ids.Contains(e.ApplicationId))
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.Id)
            .ToListAsync(ct);

        return rows.Select(r => new EducationApplicationDto
        {
            Id = r.Id,
            BusinessId = r.BusinessId,
            ProviderName = names.GetValueOrDefault(r.BusinessId) ?? "",
            CourseId = r.CourseId,
            CourseName = r.CourseName,
            Status = r.Status,
            Number = r.Number,
            StudentName = r.StudentName,
            DateOfBirth = r.DateOfBirth?.ToString("yyyy-MM-dd"),
            Gender = r.Gender,
            Phone = r.Phone,
            Email = r.Email,
            Address = r.Address,
            PhotoUrl = r.PhotoUrl,
            ParentName = r.ParentName,
            ParentRelation = r.ParentRelation,
            ParentPhone = r.ParentPhone,
            ParentOccupation = r.ParentOccupation,
            Qualification = r.Qualification,
            PreviousInstitution = r.PreviousInstitution,
            Board = r.Board,
            Marks = r.Marks,
            YearOfPassing = r.YearOfPassing,
            Statement = r.Statement,
            RegistrationFee = r.RegistrationFee,
            PayMethod = r.PayMethod,
            PayRef = r.PayRef,
            ReceiptUrl = r.ReceiptUrl,
            PaidAt = r.PaidAt,
            PaymentConfirmedAt = r.PaymentConfirmedAt,
            InvoiceId = forOwner ? r.InvoiceId : null,
            InterviewAt = r.InterviewAt,
            InterviewNote = r.InterviewNote,
            OwnerNote = r.OwnerNote,
            SubmittedAt = r.SubmittedAt,
            CreatedAt = r.CreatedAt,
            UpdatedAt = r.UpdatedAt,
            Documents = documents.Where(d => d.ApplicationId == r.Id)
                .Select(d => new ApplicationDocumentDto(d.Id, d.Kind, d.Name, d.Url, d.CreatedAt)).ToList(),
            Events = events.Where(e => e.ApplicationId == r.Id)
                .Select(e => new ApplicationEventDto(e.Status, e.Note, e.By, e.CreatedAt)).ToList()
        }).ToList();
    }

    /// <summary>"7 Oct, 10:30 AM", in Indian time.</summary>
    private static string When(DateTimeOffset at) =>
        at.ToOffset(Ist).ToString("d MMM, h:mm tt", CultureInfo.InvariantCulture);

    private static string? Clean(string? text, int max)
    {
        var t = (text ?? "").Trim();
        return t.Length == 0 ? null : t.Length <= max ? t : t[..max];
    }

    private static string? Cap(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}

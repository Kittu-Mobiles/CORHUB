using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Manages My Training & Career workflows that sit alongside courses and
/// batches: Placement/Recruitment Job Vacancies, Candidate Job Applications,
/// and Career Counselling / Resume & Interview service requests.
/// </summary>
public class TrainingCareerService(EstateHubContext db, PushQueue push)
{
    private static readonly string[] JobTypes = ["Full Time", "Part Time", "Contract", "Internship"];
    private static readonly string[] WorkModes = ["Onsite", "Remote", "Hybrid"];
    private static readonly string[] JobStatuses = ["draft", "published", "closed"];
    private static readonly string[] AppStatuses = ["submitted", "review", "shortlisted", "interview", "selected", "rejected", "withdrawn"];
    private static readonly string[] CareerKinds = ["counselling", "resume", "interview"];
    private static readonly string[] CareerStatuses = ["pending", "confirmed", "in-progress", "completed", "cancelled"];

    public async Task<TrainingCareerSummaryDto> SummaryAsync(Guid businessId, CancellationToken ct)
    {
        var courses = await db.EducationCourses.AsNoTracking()
            .Where(c => c.BusinessId == businessId)
            .Select(c => new { c.IsActive })
            .ToListAsync(ct);

        var batches = await db.EducationBatches.AsNoTracking()
            .Where(b => b.BusinessId == businessId)
            .Select(b => new { b.IsActive })
            .ToListAsync(ct);

        var jobs = await db.JobVacancies.AsNoTracking()
            .Where(j => j.BusinessId == businessId)
            .Select(j => j.Status)
            .ToListAsync(ct);

        var apps = await db.JobApplications.AsNoTracking()
            .Where(a => a.BusinessId == businessId)
            .Select(a => a.Status)
            .ToListAsync(ct);

        var reqs = await db.CareerServiceRequests.AsNoTracking()
            .Where(r => r.BusinessId == businessId)
            .Select(r => r.Status)
            .ToListAsync(ct);

        return new TrainingCareerSummaryDto(
            TotalCourses: courses.Count,
            ActiveCourses: courses.Count(c => c.IsActive),
            TotalBatches: batches.Count,
            ActiveBatches: batches.Count(b => b.IsActive),
            TotalJobs: jobs.Count,
            ActiveJobs: jobs.Count(s => s == "published"),
            ClosedJobs: jobs.Count(s => s == "closed"),
            TotalJobApplications: apps.Count,
            NewJobApplications: apps.Count(s => s == "submitted"),
            ShortlistedApplications: apps.Count(s => s == "shortlisted"),
            InterviewApplications: apps.Count(s => s == "interview"),
            SelectedApplications: apps.Count(s => s == "selected"),
            TotalCareerRequests: reqs.Count,
            PendingCareerRequests: reqs.Count(s => s == "pending"),
            ConfirmedCareerRequests: reqs.Count(s => s == "confirmed" || s == "in-progress"),
            CompletedCareerRequests: reqs.Count(s => s == "completed"));
    }

    /* ------------------------------- jobs ------------------------------- */

    public async Task<IReadOnlyList<JobVacancyDto>> OwnerJobsAsync(Guid businessId, CancellationToken ct)
    {
        var jobs = await db.JobVacancies.AsNoTracking()
            .Where(j => j.BusinessId == businessId)
            .OrderByDescending(j => j.CreatedAt)
            .ToListAsync(ct);

        var counts = await db.JobApplications.AsNoTracking()
            .Where(a => a.BusinessId == businessId)
            .GroupBy(a => a.JobVacancyId)
            .Select(g => new { JobId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.JobId, x => x.Count, ct);

        var name = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => b.TradeName)
            .FirstOrDefaultAsync(ct);

        return jobs.Select(j => ToJobDto(j, name, counts.GetValueOrDefault(j.Id, 0))).ToList();
    }

    public async Task<IReadOnlyList<JobVacancyDto>> PublicJobsAsync(
        string? categoryId, string? city, string? jobType, string? workMode, string? q, CancellationToken ct)
    {
        var query = db.JobVacancies.AsNoTracking().Where(j => j.Status == "published");

        if (!string.IsNullOrWhiteSpace(categoryId))
            query = query.Where(j => j.CategoryId == categoryId.Trim());
        if (!string.IsNullOrWhiteSpace(city))
            query = query.Where(j => j.City != null && j.City.ToLower().Contains(city.Trim().ToLower()));
        if (!string.IsNullOrWhiteSpace(jobType))
            query = query.Where(j => j.JobType == jobType.Trim());
        if (!string.IsNullOrWhiteSpace(workMode))
            query = query.Where(j => j.WorkMode == workMode.Trim());
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(j =>
                j.JobTitle.ToLower().Contains(term) ||
                (j.CompanyName != null && j.CompanyName.ToLower().Contains(term)) ||
                (j.RequiredSkills != null && j.RequiredSkills.ToLower().Contains(term)) ||
                (j.Subcategory != null && j.Subcategory.ToLower().Contains(term)));
        }

        var list = await query.OrderByDescending(j => j.CreatedAt).Take(100).ToListAsync(ct);
        var bizIds = list.Select(j => j.BusinessId).Distinct().ToList();
        var names = await db.Businesses.AsNoTracking()
            .Where(b => bizIds.Contains(b.Id))
            .ToDictionaryAsync(b => b.Id, b => b.TradeName, ct);

        return list.Select(j => ToJobDto(j, names.GetValueOrDefault(j.BusinessId), 0)).ToList();
    }

    public async Task<(JobVacancyDto? Data, string? Error)> SaveJobAsync(
        Guid businessId, SaveJobVacancyRequest req, CancellationToken ct)
    {
        var title = (req.JobTitle ?? "").Trim();
        if (title.Length < 2)
            return (null, "Enter a job title.");

        var jobType = JobTypes.FirstOrDefault(t => string.Equals(t, (req.JobType ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Full Time";
        var workMode = WorkModes.FirstOrDefault(m => string.Equals(m, (req.WorkMode ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Onsite";
        var status = JobStatuses.FirstOrDefault(s => string.Equals(s, (req.Status ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? "published";

        DateOnly? deadline = null;
        if (!string.IsNullOrWhiteSpace(req.ApplicationDeadline) && DateOnly.TryParse(req.ApplicationDeadline, out var d))
            deadline = d;

        JobVacancy? row;
        if (req.Id is { } id && id != Guid.Empty)
        {
            row = await db.JobVacancies.FirstOrDefaultAsync(j => j.Id == id && j.BusinessId == businessId, ct);
            if (row is null)
                return (null, "That job vacancy was not found.");
        }
        else
        {
            row = new JobVacancy { BusinessId = businessId };
            db.JobVacancies.Add(row);
        }

        row.JobTitle = title;
        row.CategoryId = NullIfBlank(req.CategoryId);
        row.Subcategory = NullIfBlank(req.Subcategory);
        row.CompanyName = NullIfBlank(req.CompanyName);
        row.CompanyDescription = NullIfBlank(req.CompanyDescription);
        row.JobDescription = NullIfBlank(req.JobDescription);
        row.RequiredQualification = NullIfBlank(req.RequiredQualification);
        row.RequiredSkills = NullIfBlank(req.RequiredSkills);
        row.ExperienceRange = NullIfBlank(req.ExperienceRange);
        row.SalaryRange = NullIfBlank(req.SalaryRange);
        row.Country = NullIfBlank(req.Country);
        row.State = NullIfBlank(req.State);
        row.City = NullIfBlank(req.City);
        row.JobType = jobType;
        row.WorkMode = workMode;
        row.Vacancies = req.Vacancies is > 0 ? req.Vacancies : null;
        row.ApplicationDeadline = deadline;
        row.ContactDetails = NullIfBlank(req.ContactDetails);
        row.Status = status;
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);

        var bizName = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => b.TradeName)
            .FirstOrDefaultAsync(ct);
        var count = await db.JobApplications.CountAsync(a => a.JobVacancyId == row.Id, ct);
        return (ToJobDto(row, bizName, count), null);
    }

    public async Task<string?> SetJobStatusAsync(Guid businessId, Guid id, string status, CancellationToken ct)
    {
        var norm = JobStatuses.FirstOrDefault(s => string.Equals(s, status.Trim(), StringComparison.OrdinalIgnoreCase));
        if (norm is null)
            return "Status must be draft, published or closed.";

        var row = await db.JobVacancies.FirstOrDefaultAsync(j => j.Id == id && j.BusinessId == businessId, ct);
        if (row is null)
            return "That job vacancy was not found.";

        row.Status = norm;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task<string?> RemoveJobAsync(Guid businessId, Guid id, CancellationToken ct)
    {
        var row = await db.JobVacancies.FirstOrDefaultAsync(j => j.Id == id && j.BusinessId == businessId, ct);
        if (row is null)
            return "That job vacancy was not found.";

        db.JobVacancies.Remove(row);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /* ------------------------- job applications ------------------------- */

    public async Task<IReadOnlyList<JobApplicationDto>> OwnerJobApplicationsAsync(Guid businessId, CancellationToken ct)
    {
        var apps = await db.JobApplications.AsNoTracking()
            .Where(a => a.BusinessId == businessId)
            .OrderByDescending(a => a.AppliedAt)
            .ToListAsync(ct);

        var jobIds = apps.Select(a => a.JobVacancyId).Distinct().ToList();
        var jobs = await db.JobVacancies.AsNoTracking()
            .Where(j => jobIds.Contains(j.Id))
            .ToDictionaryAsync(j => j.Id, ct);

        return apps.Select(a =>
        {
            jobs.TryGetValue(a.JobVacancyId, out var j);
            return ToAppDto(a, j?.JobTitle ?? "Job vacancy", j?.CompanyName);
        }).ToList();
    }

    public async Task<IReadOnlyList<JobApplicationDto>> UserJobApplicationsAsync(Guid accountId, CancellationToken ct)
    {
        var apps = await db.JobApplications.AsNoTracking()
            .Where(a => a.AccountId == accountId)
            .OrderByDescending(a => a.AppliedAt)
            .ToListAsync(ct);

        var jobIds = apps.Select(a => a.JobVacancyId).Distinct().ToList();
        var jobs = await db.JobVacancies.AsNoTracking()
            .Where(j => jobIds.Contains(j.Id))
            .ToDictionaryAsync(j => j.Id, ct);

        return apps.Select(a =>
        {
            jobs.TryGetValue(a.JobVacancyId, out var j);
            return ToAppDto(a, j?.JobTitle ?? "Job vacancy", j?.CompanyName);
        }).ToList();
    }

    public async Task<(JobApplicationDto? Data, string? Error)> SubmitJobApplicationAsync(
        Guid accountId, SubmitJobApplicationRequest req, CancellationToken ct)
    {
        var name = (req.CandidateName ?? "").Trim();
        if (name.Length < 2)
            return (null, "Enter your full name.");

        var job = await db.JobVacancies.AsNoTracking()
            .FirstOrDefaultAsync(j => j.Id == req.JobVacancyId && j.Status == "published", ct);
        if (job is null)
            return (null, "That job is no longer open for applications.");

        var nextNo = (await db.JobApplications
            .Where(a => a.BusinessId == job.BusinessId)
            .MaxAsync(a => (int?)a.Number, ct) ?? 0) + 1;

        var row = new JobApplication
        {
            JobVacancyId = job.Id,
            BusinessId = job.BusinessId,
            AccountId = accountId,
            Number = nextNo,
            CandidateName = name,
            Email = NullIfBlank(req.Email),
            Mobile = NullIfBlank(req.Mobile),
            Qualification = NullIfBlank(req.Qualification),
            Experience = NullIfBlank(req.Experience),
            Skills = NullIfBlank(req.Skills),
            CurrentLocation = NullIfBlank(req.CurrentLocation),
            ExpectedSalary = NullIfBlank(req.ExpectedSalary),
            ResumeUrl = NullIfBlank(req.ResumeUrl),
            CoverLetter = NullIfBlank(req.CoverLetter),
            Status = "submitted"
        };

        db.JobApplications.Add(row);
        await db.SaveChangesAsync(ct);

        var ownerId = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == job.BusinessId)
            .Select(b => b.OwnerId)
            .FirstOrDefaultAsync(ct);
        if (ownerId != Guid.Empty)
        {
            push.Enqueue(new PushNote(
                ownerId,
                $"New candidate: {job.JobTitle}",
                PushQueue.Preview($"{row.CandidateName} applied for {job.JobTitle}. Open Candidate Applications to review."),
                "/owner/training-career/candidates",
                $"job-app-{row.Id}"));
        }

        return (ToAppDto(row, job.JobTitle, job.CompanyName), null);
    }

    public async Task<string?> UpdateJobApplicationStatusAsync(
        Guid businessId, UpdateJobApplicationStatusRequest req, CancellationToken ct)
    {
        var norm = AppStatuses.FirstOrDefault(s => string.Equals(s, req.Status.Trim(), StringComparison.OrdinalIgnoreCase));
        if (norm is null)
            return "Invalid job application status.";

        var row = await db.JobApplications.FirstOrDefaultAsync(a => a.Id == req.Id && a.BusinessId == businessId, ct);
        if (row is null)
            return "That candidate application was not found.";

        row.Status = norm;
        row.OwnerNote = NullIfBlank(req.OwnerNote) ?? row.OwnerNote;
        if (req.InterviewAt is not null)
            row.InterviewAt = req.InterviewAt;
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);

        var jobTitle = await db.JobVacancies.AsNoTracking()
            .Where(j => j.Id == row.JobVacancyId)
            .Select(j => j.JobTitle)
            .FirstOrDefaultAsync(ct) ?? "your job application";
        push.Enqueue(new PushNote(
            row.AccountId,
            $"Job application update: {jobTitle}",
            PushQueue.Preview($"Your application status is now {norm}.{(string.IsNullOrWhiteSpace(row.OwnerNote) ? "" : " " + row.OwnerNote)}"),
            "/my-education",
            $"job-app-{row.Id}"));

        return null;
    }

    /* ---------------------- career service requests --------------------- */

    public async Task<IReadOnlyList<CareerServiceRequestDto>> OwnerCareerRequestsAsync(Guid businessId, CancellationToken ct)
    {
        var list = await db.CareerServiceRequests.AsNoTracking()
            .Where(r => r.BusinessId == businessId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(ct);

        var bizName = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == businessId)
            .Select(b => b.TradeName)
            .FirstOrDefaultAsync(ct);

        return list.Select(r => ToCareerDto(r, bizName)).ToList();
    }

    public async Task<IReadOnlyList<CareerServiceRequestDto>> UserCareerRequestsAsync(Guid accountId, CancellationToken ct)
    {
        var list = await db.CareerServiceRequests.AsNoTracking()
            .Where(r => r.AccountId == accountId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(ct);

        var bizIds = list.Select(r => r.BusinessId).Distinct().ToList();
        var names = await db.Businesses.AsNoTracking()
            .Where(b => bizIds.Contains(b.Id))
            .ToDictionaryAsync(b => b.Id, b => b.TradeName, ct);

        return list.Select(r => ToCareerDto(r, names.GetValueOrDefault(r.BusinessId))).ToList();
    }

    public async Task<(CareerServiceRequestDto? Data, string? Error)> SubmitCareerRequestAsync(
        Guid accountId, SubmitCareerServiceRequest req, CancellationToken ct)
    {
        var name = (req.CustomerName ?? "").Trim();
        var svc = (req.ServiceName ?? "").Trim();
        if (name.Length < 2)
            return (null, "Enter your name.");
        if (svc.Length < 2)
            return (null, "Select a service.");

        var kind = CareerKinds.FirstOrDefault(k => string.Equals(k, (req.ServiceKind ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? "counselling";
        var biz = await db.Businesses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == req.BusinessId, ct);
        if (biz is null)
            return (null, "That provider was not found.");

        DateOnly? prefDate = null;
        if (!string.IsNullOrWhiteSpace(req.PreferredDate) && DateOnly.TryParse(req.PreferredDate, out var d))
            prefDate = d;

        var row = new CareerServiceRequest
        {
            BusinessId = req.BusinessId,
            AccountId = accountId,
            CourseId = req.CourseId,
            ServiceKind = kind,
            ServiceName = svc,
            CustomerName = name,
            CustomerPhone = NullIfBlank(req.CustomerPhone),
            CustomerEmail = NullIfBlank(req.CustomerEmail),
            DeliveryMode = NullIfBlank(req.DeliveryMode),
            PreferredDate = prefDate,
            PreferredTiming = NullIfBlank(req.PreferredTiming),
            ResumeUrl = NullIfBlank(req.ResumeUrl),
            Notes = NullIfBlank(req.Notes),
            Status = "pending"
        };

        db.CareerServiceRequests.Add(row);
        await db.SaveChangesAsync(ct);

        push.Enqueue(new PushNote(
            biz.OwnerId,
            $"New career request: {row.ServiceName}",
            PushQueue.Preview($"{row.CustomerName} requested {row.ServiceName}. Open Career Services to confirm."),
            "/owner/training-career/requests",
            $"career-req-{row.Id}"));

        return (ToCareerDto(row, biz.TradeName), null);
    }

    public async Task<string?> UpdateCareerRequestStatusAsync(
        Guid businessId, UpdateCareerRequestStatusRequest req, CancellationToken ct)
    {
        var norm = CareerStatuses.FirstOrDefault(s => string.Equals(s, req.Status.Trim(), StringComparison.OrdinalIgnoreCase));
        if (norm is null)
            return "Invalid status.";

        var row = await db.CareerServiceRequests.FirstOrDefaultAsync(r => r.Id == req.Id && r.BusinessId == businessId, ct);
        if (row is null)
            return "That service request was not found.";

        row.Status = norm;
        row.OwnerNote = NullIfBlank(req.OwnerNote) ?? row.OwnerNote;
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);

        push.Enqueue(new PushNote(
            row.AccountId,
            $"Service request update: {row.ServiceName}",
            PushQueue.Preview($"Your request status is now {norm}.{(string.IsNullOrWhiteSpace(row.OwnerNote) ? "" : " " + row.OwnerNote)}"),
            "/my-education",
            $"career-req-{row.Id}"));

        return null;
    }

    /* ------------------------------ helpers ------------------------------ */

    private static string? NullIfBlank(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static JobVacancyDto ToJobDto(JobVacancy j, string? consultancyName, int appCount) => new(
        j.Id,
        j.BusinessId,
        consultancyName,
        j.JobTitle,
        j.CategoryId,
        j.Subcategory,
        j.CompanyName,
        j.CompanyDescription,
        j.JobDescription,
        j.RequiredQualification,
        j.RequiredSkills,
        j.ExperienceRange,
        j.SalaryRange,
        j.Country,
        j.State,
        j.City,
        j.JobType,
        j.WorkMode,
        j.Vacancies,
        j.ApplicationDeadline?.ToString("yyyy-MM-dd"),
        j.ContactDetails,
        j.Status,
        appCount,
        j.CreatedAt);

    private static JobApplicationDto ToAppDto(JobApplication a, string jobTitle, string? companyName) => new(
        a.Id,
        a.JobVacancyId,
        jobTitle,
        companyName,
        a.Number,
        a.CandidateName,
        a.Email,
        a.Mobile,
        a.Qualification,
        a.Experience,
        a.Skills,
        a.CurrentLocation,
        a.ExpectedSalary,
        a.ResumeUrl,
        a.CoverLetter,
        a.Status,
        a.OwnerNote,
        a.InterviewAt,
        a.AppliedAt);

    private static CareerServiceRequestDto ToCareerDto(CareerServiceRequest r, string? providerName) => new(
        r.Id,
        r.BusinessId,
        providerName,
        r.CourseId,
        r.ServiceKind,
        r.ServiceName,
        r.CustomerName,
        r.CustomerPhone,
        r.CustomerEmail,
        r.DeliveryMode,
        r.PreferredDate?.ToString("yyyy-MM-dd"),
        r.PreferredTiming,
        r.ResumeUrl,
        r.Notes,
        r.OwnerNote,
        r.Status,
        r.CreatedAt);
}

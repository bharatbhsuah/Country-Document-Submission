using CountryDocs.Application;
using FluentValidation;

namespace CountryDocs.Api.Validation;

public sealed class CreateSubmissionRequestValidator : AbstractValidator<CreateSubmissionRequest>
{
    public CreateSubmissionRequestValidator()
    {
        RuleFor(item => item.CountryCode).NotEmpty().MaximumLength(2);
        RuleFor(item => item.Title).NotEmpty().MaximumLength(200);
    }
}

public sealed class SubmissionListQueryValidator : AbstractValidator<SubmissionListQuery>
{
    public SubmissionListQueryValidator()
    {
        RuleFor(item => item.CountryCode).MaximumLength(2).When(item => item.CountryCode is not null);
        RuleFor(item => item.Page).GreaterThan(0);
        RuleFor(item => item.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class UploadDraftDocumentRequest
{
    public IFormFile? File { get; init; }
}

public sealed class UploadDraftDocumentRequestValidator : AbstractValidator<UploadDraftDocumentRequest>
{
    public UploadDraftDocumentRequestValidator()
    {
        RuleFor(item => item.File).NotNull();
        When(item => item.File is not null, () =>
        {
            RuleFor(item => item.File!.Length).InclusiveBetween(1, 10 * 1024 * 1024);
            RuleFor(item => Path.GetExtension(item.File!.FileName)).Must(extension => extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase) || extension.Equals(".docx", StringComparison.OrdinalIgnoreCase)).WithMessage("Only PDF and DOCX files are allowed.");
            RuleFor(item => item.File!.ContentType).Must(contentType => contentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase) || contentType.Equals("application/vnd.openxmlformats-officedocument.wordprocessingml.document", StringComparison.OrdinalIgnoreCase)).WithMessage("The content type must match PDF or DOCX.");
        });
    }
}

public sealed class SubmitRequestValidator : AbstractValidator<SubmitRequest>
{
    public SubmitRequestValidator() => RuleFor(item => item.ReviewerId).NotEmpty();
}

public sealed class ApproveRequestValidator : AbstractValidator<ApproveRequest>
{
    public ApproveRequestValidator() => RuleFor(item => item.Comment).MaximumLength(2000);
}

public sealed class ReturnRequestValidator : AbstractValidator<ReturnRequest>
{
    public ReturnRequestValidator() => RuleFor(item => item.Comment).NotEmpty().MaximumLength(2000);
}

public sealed class DistributeRequestValidator : AbstractValidator<DistributeRequest>
{
    public DistributeRequestValidator() => RuleFor(item => item.RecipientId).NotEmpty();
}

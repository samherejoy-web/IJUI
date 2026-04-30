using FluentValidation;

namespace InfoJoy.Api.Validators;

public class SearchPageValidator : AbstractValidator<SearchPageDto>
{
    public SearchPageValidator()
    {
        RuleFor(x => x.Page).GreaterThan(0);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        RuleFor(x => x.Keyword).MaximumLength(500).When(x => x.Keyword != null);
    }
}
public record SearchPageDto(int Page, int PageSize, string? Keyword);

public class SemanticQueryValidator : AbstractValidator<SemanticQueryDto>
{
    public SemanticQueryValidator()
    {
        RuleFor(x => x.Query)
            .NotEmpty().WithMessage("Query is required")
            .MinimumLength(3).WithMessage("Query must be at least 3 characters")
            .MaximumLength(500).WithMessage("Query must not exceed 500 characters");
    }
}
public record SemanticQueryDto(string Query);

using OBDetektiv.Core;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    public NextInvestigation? NextReview { get; private set; }
    public string NextReviewText => NextReview?.Summary ?? "";
    public bool HasNextReview => NextReview != null;
    private void SetNextInvestigation(NextInvestigation? value)
    {
        NextReview = value;
        Notify(nameof(NextReview));
        Notify(nameof(NextReviewText));
        Notify(nameof(HasNextReview));
    }
}

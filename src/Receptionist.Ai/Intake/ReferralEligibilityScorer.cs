namespace Receptionist.Ai.Intake;

public sealed record ReferralEligibilityResult(
    int Score,
    string Recommendation,
    IReadOnlyList<string> Reasons);

/// <summary>
/// Advisory non-clinical eligibility check for Flow 1 provider referrals.
/// Final accept/decline remains with the agency owner.
/// </summary>
public static class ReferralEligibilityScorer
{
    private static readonly string[] ClinicalExclusionKeywords =
    [
        "iv infusion", "ventilator", "tracheostomy", "dialysis", "acute stroke",
        "intensive care", "icu", "surgical procedure", "prescription dosing"
    ];

    public static ReferralEligibilityResult Evaluate(ProviderReferral referral, string? serviceAreaText)
    {
        var score = 0;
        var reasons = new List<string>();

        // 1. Service area / city match (up to 40 pts)
        if (!string.IsNullOrWhiteSpace(serviceAreaText) && !string.IsNullOrWhiteSpace(referral.PatientCity))
        {
            var area = serviceAreaText.ToLowerInvariant();
            var city = referral.PatientCity.Trim().ToLowerInvariant();
            if (area.Contains(city, StringComparison.Ordinal))
            {
                score += 40;
                reasons.Add($"Location '{referral.PatientCity}' matches configured service area.");
            }
            else
            {
                reasons.Add($"Location '{referral.PatientCity}' needs manual service-area check.");
            }
        }
        else
        {
            score += 20;
            reasons.Add("Service area not configured; manual location review recommended.");
        }

        // 2. Contactability (up to 25 pts)
        if (!string.IsNullOrWhiteSpace(referral.ProviderPhone) || !string.IsNullOrWhiteSpace(referral.ProviderEmail))
        {
            score += 25;
            reasons.Add("Provider callback contact provided.");
        }

        // 3. Required patient identifiers (up to 15 pts)
        if (!string.IsNullOrWhiteSpace(referral.PatientName) && !string.IsNullOrWhiteSpace(referral.PatientId))
        {
            score += 15;
            reasons.Add("Patient name and member ID captured.");
        }

        // 4. Non-clinical scope check (up to 20 pts)
        var summary = (referral.ProblemSummary ?? "").ToLowerInvariant();
        var matchedExclusion = ClinicalExclusionKeywords.FirstOrDefault(k => summary.Contains(k, StringComparison.Ordinal));
        if (matchedExclusion is null)
        {
            score += 20;
            reasons.Add("No obvious acute/excluded clinical keywords detected.");
        }
        else
        {
            reasons.Add($"Flagged term '{matchedExclusion}' — requires clinical supervisor review.");
        }

        var recommendation = score >= 80
            ? "LikelyEligible"
            : score >= 50
                ? "NeedsReview"
                : "ManualCheckRequired";

        return new ReferralEligibilityResult(score, recommendation, reasons);
    }
}

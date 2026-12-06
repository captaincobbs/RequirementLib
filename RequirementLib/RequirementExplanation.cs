using System.Collections.Generic;

namespace RequirementLib
{
    public sealed record RequirementGroupExplanation(string Group, bool Passed, IReadOnlyList<IntegrationStatus> Candidates);

    public sealed record RequirementExplanation(bool Passed, IReadOnlyList<RequirementGroupExplanation> Groups);
}

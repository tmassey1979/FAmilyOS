using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.CheckIns;

public static class ToddlerChartAccessPolicy
{
    public static bool CanAccess(FamilyRole currentRole, Guid currentMemberId, Guid targetMemberId)
        => currentRole is FamilyRole.Owner or FamilyRole.Adult
            || currentRole == FamilyRole.Child && currentMemberId == targetMemberId;
}

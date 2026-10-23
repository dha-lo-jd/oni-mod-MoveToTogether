using HarmonyLib;
using KMod;

namespace MoveToTogether
{
    public sealed class MoveToTogetherMod : UserMod2
    {
        public override void OnLoad(Harmony harmony)
        {
            base.OnLoad(harmony);
            ClearReservationsPatcher.Apply(harmony);
        }
    }
}

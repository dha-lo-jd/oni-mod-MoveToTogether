#if DEBUG
// In-game tests run by Gravitas.TestHarness:
//   python Gravitas.TestProbe/probe.py run --project <this repo> --tests '{"tags":["movetotogether"]}'
// Needs HarnessDllPath in Local.Build.props.
using System.Linq;
using Gravitas.TestHarness;
using HarmonyLib;

namespace MoveToTogether
{
    internal static class HarnessTests
    {
        private static void AssertPatched(System.Reflection.MethodBase method, string label)
        {
            Check.True(method != null, label + " was not found in the game (renamed or removed?)");
            var info = Harmony.GetPatchInfo(method);
            var ours = info != null && info.Prefixes.Concat(info.Postfixes)
                .Any(p => p.owner.Contains("MoveToTogether"));
            Check.True(ours, label + " is not patched by MoveToTogether");
        }

        [HarnessTest(Name = "movetotogether.patches_applied", Tags = "movetotogether")]
        public static void PatchesApplied()
        {
            AssertPatched(AccessTools.Constructor(typeof(MovePickupableChore),
                new[] { typeof(IStateMachineTarget), typeof(UnityEngine.GameObject), typeof(System.Action<Chore>) }),
                "MovePickupableChore..ctor");
            AssertPatched(AccessTools.Method(typeof(MovePickupableChore), nameof(MovePickupableChore.Cleanup)),
                "MovePickupableChore.Cleanup");
            AssertPatched(AccessTools.Method(typeof(MovePickupableChore.States), "IsDeliveryComplete"),
                "States.IsDeliveryComplete");
            AssertPatched(AccessTools.Method(typeof(CancellableMove), nameof(CancellableMove.OnChoreEnd)),
                "CancellableMove.OnChoreEnd");
            AssertPatched(AccessTools.Method(typeof(CancellableMove), nameof(CancellableMove.SetMovable)),
                "CancellableMove.SetMovable");
            AssertPatched(AccessTools.Method(typeof(CancellableMove), "OnSpawn"), "CancellableMove.OnSpawn");
            AssertPatched(AccessTools.Method(typeof(CancellableMove), nameof(CancellableMove.OnCancel),
                new[] { typeof(Movable) }), "CancellableMove.OnCancel");
        }

        [HarnessTest(Name = "movetotogether.clear_reservations_skipped", Tags = "movetotogether")]
        public static void ClearReservationsSkipped()
        {
            Check.True(ClearReservationsPatcher.PatchedCount > 0,
                "the Pickupable.ClearReservations call was not found in MovePickupableChore");
        }
    }
}
#endif

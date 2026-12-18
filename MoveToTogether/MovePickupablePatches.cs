using System;
using HarmonyLib;

namespace MoveToTogether
{
    // Hooks that route the vanilla Move To chore life cycle through MoveChoreRegistry.

    [HarmonyPatch(typeof(MovePickupableChore), MethodType.Constructor,
        typeof(IStateMachineTarget), typeof(UnityEngine.GameObject), typeof(Action<Chore>))]
    internal static class MovePickupableChore_Ctor_Patch
    {
        private static void Postfix(MovePickupableChore __instance, UnityEngine.GameObject pickupable)
        {
            var component = pickupable != null ? pickupable.GetComponent<Pickupable>() : null;
            if (component != null && !Movable.IsCritterPickupable(pickupable))
            {
                __instance.AddPrecondition(MoveChoreRegistry.HasUnreservedAmount, component);
            }

            MoveChoreRegistry.Register(__instance);
        }
    }

    [HarmonyPatch(typeof(MovePickupableChore), nameof(MovePickupableChore.Cleanup))]
    internal static class MovePickupableChore_Cleanup_Patch
    {
        private static void Postfix(MovePickupableChore __instance)
        {
            MoveChoreRegistry.Unregister(__instance);
        }
    }

    // The spare was taken (or its source changed reachability): provide the next one.
    [HarmonyPatch(typeof(MovePickupableChore), nameof(MovePickupableChore.Begin))]
    internal static class MovePickupableChore_Begin_Patch
    {
        private static void Postfix(MovePickupableChore __instance)
        {
            if (__instance.movePlacer != null)
            {
                MoveChoreRegistry.RebuildNextTick(__instance.movePlacer.GetComponent<CancellableMove>());
            }
        }
    }

    [HarmonyPatch(typeof(MovePickupableChore), "OnReachableChanged")]
    internal static class MovePickupableChore_OnReachableChanged_Patch
    {
        private static void Postfix(MovePickupableChore __instance)
        {
            if (__instance.movePlacer != null)
            {
                MoveChoreRegistry.RebuildNextTick(__instance.movePlacer.GetComponent<CancellableMove>());
            }
        }
    }

    // One chore handles exactly one trip; a finished chore is replaced by OnChoreEnd.
    [HarmonyPatch(typeof(MovePickupableChore.States), "IsDeliveryComplete")]
    internal static class MovePickupableChore_IsDeliveryComplete_Patch
    {
        private static bool Prefix(ref bool __result)
        {
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(CancellableMove), nameof(CancellableMove.OnChoreEnd))]
    internal static class CancellableMove_OnChoreEnd_Patch
    {
        private static bool Prefix(CancellableMove __instance, Chore chore)
        {
            MoveChoreRegistry.OnChoreEnd(__instance, chore);
            return false;
        }
    }

    // Deferred so split-off chunks that are being picked up are already inside the carrier's storage.
    [HarmonyPatch(typeof(CancellableMove), nameof(CancellableMove.SetMovable))]
    internal static class CancellableMove_SetMovable_Patch
    {
        private static void Postfix(CancellableMove __instance)
        {
            MoveChoreRegistry.RebuildNextTick(__instance);
        }
    }

    [HarmonyPatch(typeof(CancellableMove), "OnSpawn")]
    internal static class CancellableMove_OnSpawn_Patch
    {
        private static void Postfix(CancellableMove __instance)
        {
            MoveChoreRegistry.RebuildNextTick(__instance);
        }
    }

    [HarmonyPatch(typeof(CancellableMove), nameof(CancellableMove.OnCancel), typeof(Movable))]
    internal static class CancellableMove_OnCancel_Patch
    {
        private static void Postfix(CancellableMove __instance, Movable cancel_movable)
        {
            MoveChoreRegistry.CancelAll(__instance, cancel_movable);
            if (__instance != null && __instance.movingObjects.Count > 0)
            {
                MoveChoreRegistry.Rebuild(__instance);
            }
        }
    }
}

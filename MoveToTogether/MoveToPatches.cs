using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace MoveToTogether
{
    /// <summary>
    ///     Allows several duplicants to work on one "Move To" order at the same time.
    ///     Vanilla keeps a single MovePickupableChore per placer (one dupe) and wipes the reservations of the
    ///     source pickupable when a trip starts. Here one chore per carry-load is kept alive and the
    ///     reservations are shared, like FetchChore does for storage deliveries.
    /// </summary>
    internal static class MoveChoreRegistry
    {
        private const float AssumedCarryAmount = 200f;

        private static readonly ConditionalWeakTable<CancellableMove, List<MovePickupableChore>> Chores =
            new ConditionalWeakTable<CancellableMove, List<MovePickupableChore>>();

        private static readonly AccessTools.FieldRef<CancellableMove, MovePickupableChore> FetchChoreRef =
            AccessTools.FieldRefAccess<CancellableMove, MovePickupableChore>("fetchChore");

        public static readonly Chore.Precondition HasUnreservedAmount = new Chore.Precondition
        {
            id = "MoveToTogether.HasUnreservedAmount",
            description = "Unreserved amount available",
            fn = delegate(ref Chore.Precondition.Context context, object data)
            {
                var pickupable = data as Pickupable;
                return pickupable != null && pickupable.storage == null && pickupable.UnreservedFetchAmount > 0f;
            }
        };

        public static void Register(MovePickupableChore chore)
        {
            var placer = chore.movePlacer != null ? chore.movePlacer.GetComponent<CancellableMove>() : null;
            if (placer == null)
            {
                return;
            }

            var list = Chores.GetOrCreateValue(placer);
            if (!list.Contains(chore))
            {
                list.Add(chore);
            }
        }

        public static void Unregister(MovePickupableChore chore)
        {
            var placer = chore.movePlacer != null ? chore.movePlacer.GetComponent<CancellableMove>() : null;
            if (placer == null)
            {
                return;
            }

            if (Chores.TryGetValue(placer, out var list))
            {
                list.Remove(chore);
            }

            if (FetchChoreRef(placer) == chore)
            {
                FetchChoreRef(placer) = null;
            }
        }

        public static void OnChoreEnd(CancellableMove placer, Chore ended)
        {
            if (ended is MovePickupableChore ending)
            {
                Unregister(ending);
            }

            if (placer == null)
            {
                return;
            }

            if (!HasAnyTarget(placer))
            {
                CancelAll(placer);
                Util.KDestroyGameObject(placer.gameObject);
                return;
            }

            Rebuild(placer);
        }

        public static void CancelAll(CancellableMove placer, Movable only = null)
        {
            if (!Chores.TryGetValue(placer, out var list))
            {
                return;
            }

            foreach (var chore in list.ToList())
            {
                if (only == null || SourceOf(chore) == only.gameObject)
                {
                    chore.Cancel("CancelMove");
                }
            }
        }

        public static void Rebuild(CancellableMove placer)
        {
            if (placer == null || placer.gameObject == null)
            {
                return;
            }

            var list = Chores.GetOrCreateValue(placer);
            var placerCell = Grid.PosToCell(placer);

            foreach (var chore in list.ToList())
            {
                var source = SourceOf(chore);
                var stale = source == null || source.GetComponent<Pickupable>()?.storage != null ||
                            placer.movingObjects.All(r => r.Get() == null || r.Get().gameObject != source);
                if (stale && chore.driver == null)
                {
                    chore.Cancel("StaleMoveSource");
                }
            }

            foreach (var movableRef in placer.movingObjects.ToList())
            {
                var movable = movableRef?.Get();
                if (movable == null || Grid.PosToCell(movable) == placerCell)
                {
                    continue;
                }

                var pickupable = movable.GetComponent<Pickupable>();
                if (pickupable == null || pickupable.storage != null)
                {
                    continue;
                }

                var desired = Mathf.Max(1, Mathf.CeilToInt(pickupable.TotalAmount / AssumedCarryAmount));
                var existing = list.Count(c => SourceOf(c) == movable.gameObject);
                for (var i = existing; i < desired; i++)
                {
                    var chore = new MovePickupableChore(placer, movable.gameObject, placer.OnChoreEnd);
                    if (FetchChoreRef(placer) == null)
                    {
                        FetchChoreRef(placer) = chore;
                    }
                }
            }
        }

        private static bool HasAnyTarget(CancellableMove placer)
        {
            return placer.movingObjects.Any(r => r != null && r.Get() != null);
        }

        private static GameObject SourceOf(MovePickupableChore chore)
        {
            return chore.smi?.sm?.pickupablesource?.Get(chore.smi);
        }
    }

    [HarmonyPatch(typeof(MovePickupableChore), MethodType.Constructor,
        typeof(IStateMachineTarget), typeof(GameObject), typeof(Action<Chore>))]
    internal static class MovePickupableChore_Ctor_Patch
    {
        private static void Postfix(MovePickupableChore __instance, GameObject pickupable)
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

    [HarmonyPatch(typeof(CancellableMove), nameof(CancellableMove.SetMovable))]
    internal static class CancellableMove_SetMovable_Patch
    {
        // Deferred so split-off chunks that are being picked up are already inside the carrier's storage.
        private static void Postfix(CancellableMove __instance)
        {
            GameScheduler.Instance.ScheduleNextFrame("MoveToTogether.Rebuild",
                _ => MoveChoreRegistry.Rebuild(__instance));
        }
    }

    [HarmonyPatch(typeof(CancellableMove), "OnSpawn")]
    internal static class CancellableMove_OnSpawn_Patch
    {
        private static void Postfix(CancellableMove __instance)
        {
            GameScheduler.Instance.ScheduleNextFrame("MoveToTogether.Rebuild",
                _ => MoveChoreRegistry.Rebuild(__instance));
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

    internal static class ClearReservationsPatcher
    {
        // The vanilla fetch state wipes all reservations on the source, which would kick out other dupes.
        public static void Apply(Harmony harmony)
        {
            var clear = AccessTools.Method(typeof(Pickupable), nameof(Pickupable.ClearReservations));
            var statesType = typeof(MovePickupableChore.States);
            var candidates = statesType.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                                                   BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Concat(statesType.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public).SelectMany(t =>
                    t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                                 BindingFlags.NonPublic | BindingFlags.DeclaredOnly)));

            var prefix = new HarmonyMethod(typeof(ClearReservationsPatcher), nameof(SkipPrefix));
            var patched = 0;
            foreach (var method in candidates)
            {
                if (method.IsAbstract || method.GetMethodBody() == null)
                {
                    continue;
                }

                if (PatchProcessor.ReadMethodBody(method).Any(i => Equals(i.Value, clear)))
                {
                    harmony.Patch(method, prefix);
                    patched++;
                }
            }

            if (patched == 0)
            {
                Debug.LogWarning("[MoveToTogether] Could not find the ClearReservations call in MovePickupableChore.");
            }
        }

        private static bool SkipPrefix()
        {
            return false;
        }
    }
}

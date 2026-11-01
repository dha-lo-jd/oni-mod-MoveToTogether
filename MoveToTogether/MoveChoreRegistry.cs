using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace MoveToTogether
{
    /// <summary>
    ///     Keeps one <see cref="MovePickupableChore" /> per carry-load alive for each "Move To" placer.
    ///     Vanilla keeps a single chore per placer (one duplicant); here the chores are tracked per placer
    ///     and rebuilt whenever the set of things to move changes, so several duplicants can work in parallel.
    /// </summary>
    internal static class MoveChoreRegistry
    {
        /// <summary>Default duplicant carry capacity (kg); decides how many chores a pile is split into.</summary>
        private const float AssumedCarryAmount = 200f;

        private static readonly ConditionalWeakTable<CancellableMove, List<MovePickupableChore>> Chores =
            new ConditionalWeakTable<CancellableMove, List<MovePickupableChore>>();

        // Vanilla only creates chores while this private field is null, so it must hold a live chore.
        private static readonly AccessTools.FieldRef<CancellableMove, MovePickupableChore> FetchChoreRef =
            AccessTools.FieldRefAccess<CancellableMove, MovePickupableChore>("fetchChore");

        /// <summary>Fails once the pile has been fully reserved by other duplicants.</summary>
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
            var placer = PlacerOf(chore);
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
            var placer = PlacerOf(chore);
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

        /// <summary>Cancels the placer's chores, or only those that move <paramref name="only" />.</summary>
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

        /// <summary>Runs <see cref="Rebuild" /> on the next game tick (after pickups settled into storage).</summary>
        public static void RebuildNextTick(CancellableMove placer)
        {
            GameScheduler.Instance.ScheduleNextGameTick("MoveToTogether.Rebuild", _ => Rebuild(placer));
        }

        /// <summary>Drops idle chores whose source is gone, then tops up chores to one per carry-load.</summary>
        public static void Rebuild(CancellableMove placer)
        {
            if (placer == null || placer.gameObject == null)
            {
                return;
            }

            var list = Chores.GetOrCreateValue(placer);
            var placerCell = Grid.PosToCell(placer);
            var liveSources = new HashSet<GameObject>(
                placer.movingObjects.Select(r => r?.Get()).Where(m => m != null).Select(m => m.gameObject));

            foreach (var chore in list.ToList())
            {
                var source = SourceOf(chore);
                var stale = source == null || !liveSources.Contains(source) ||
                            source.GetComponent<Pickupable>()?.storage != null;
                if (stale && chore.driver == null)
                {
                    chore.Cancel("StaleMoveSource");
                }
            }

            foreach (var source in liveSources)
            {
                var pickupable = source.GetComponent<Pickupable>();
                if (pickupable == null || pickupable.storage != null || Grid.PosToCell(source) == placerCell)
                {
                    continue;
                }

                var desired = Mathf.Max(1, Mathf.CeilToInt(pickupable.TotalAmount / AssumedCarryAmount));
                var existing = list.Count(c => SourceOf(c) == source);
                for (var i = existing; i < desired; i++)
                {
                    // The constructor patch registers the new chore.
                    var chore = new MovePickupableChore(placer, source, placer.OnChoreEnd);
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

        private static CancellableMove PlacerOf(MovePickupableChore chore)
        {
            return chore.movePlacer != null ? chore.movePlacer.GetComponent<CancellableMove>() : null;
        }

        private static GameObject SourceOf(MovePickupableChore chore)
        {
            return chore.smi?.sm?.pickupablesource?.Get(chore.smi);
        }
    }
}

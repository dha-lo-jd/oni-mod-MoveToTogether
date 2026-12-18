using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace MoveToTogether
{
    /// <summary>
    ///     Tracks the <see cref="MovePickupableChore" />s of each "Move To" placer.
    ///     Vanilla keeps a single chore per placer (one duplicant). Here there are the chores being worked on plus one
    ///     unassigned "spare": as soon as a duplicant takes it the next one is created, so any number of duplicants can
    ///     work in parallel without piling up chores (every chore is redrawn each frame by the errands tab).
    ///     Critters need a skill, so they get their own spare and cannot hold up the items.
    /// </summary>
    internal static class MoveChoreRegistry
    {
        private sealed class PlacerState
        {
            public readonly List<MovePickupableChore> Chores = new List<MovePickupableChore>();
            public bool Rebuilding;
            public bool Scheduled;
            public bool RetryScheduled;
        }

        private static readonly ConditionalWeakTable<CancellableMove, PlacerState> States =
            new ConditionalWeakTable<CancellableMove, PlacerState>();

        // Vanilla's OnCancel dereferences this private field right after cancelling it, so it must never be reset to null.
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

            var list = States.GetOrCreateValue(placer).Chores;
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

            if (States.TryGetValue(placer, out var state))
            {
                state.Chores.Remove(chore);
                if (FetchChoreRef(placer) == chore && state.Chores.Count > 0)
                {
                    FetchChoreRef(placer) = state.Chores[0];
                }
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
            if (!States.TryGetValue(placer, out var state))
            {
                return;
            }

            foreach (var chore in state.Chores.ToList())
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
            if (placer == null)
            {
                return;
            }

            var state = States.GetOrCreateValue(placer);
            if (state.Scheduled)
            {
                return;
            }

            state.Scheduled = true;
            GameScheduler.Instance.ScheduleNextGameTick("MoveToTogether.Rebuild", _ =>
            {
                state.Scheduled = false;
                Rebuild(placer);
            });
        }

        /// <summary>Makes sure there is exactly one unassigned chore per kind (items, critters) that can be taken.</summary>
        public static void Rebuild(CancellableMove placer)
        {
            if (placer == null || placer.gameObject == null)
            {
                return;
            }

            var state = States.GetOrCreateValue(placer);
            // Cancelling a chore below calls back into OnChoreEnd, which would rebuild in the middle of this one.
            if (state.Rebuilding)
            {
                return;
            }

            state.Rebuilding = true;
            try
            {
                var placerCell = Grid.PosToCell(placer);
                var sources = placer.movingObjects.Select(r => r?.Get()).Where(m => m != null)
                    .Select(m => m.gameObject).ToList();
                var waiting = RebuildSpare(placer, state, sources, placerCell, false);
                waiting |= RebuildSpare(placer, state, sources, placerCell, true);
                if (waiting)
                {
                    RetryLater(placer, state);
                }
            }
            finally
            {
                state.Rebuilding = false;
            }
        }

        /// <returns>True if things are left to move but none of them can be reached right now.</returns>
        private static bool RebuildSpare(CancellableMove placer, PlacerState state, List<GameObject> sources,
            int placerCell, bool critters)
        {
            var available = sources.Where(s => IsCritter(s) == critters && IsAvailable(state, s, placerCell)).ToList();
            var best = available.FirstOrDefault(IsReachable);
            var anyReachable = best != null;
            if (best == null)
            {
                // Still create it, so the order shows up as an errand (and the placer turns red).
                best = available.FirstOrDefault();
            }

            MovePickupableChore spare = null;
            foreach (var chore in state.Chores.ToList())
            {
                var source = SourceOf(chore);
                if (chore.driver != null || (source != null && IsCritter(source) != critters))
                {
                    continue;
                }

                if (spare == null && source != null && available.Contains(source) &&
                    (!anyReachable || IsReachable(source)))
                {
                    spare = chore;
                }
                else
                {
                    chore.Cancel("StaleMoveSource");
                }
            }

            if (spare == null && best != null)
            {
                // The constructor patch registers the new chore.
                spare = new MovePickupableChore(placer, best, placer.OnChoreEnd);
            }

            if (spare != null && !state.Chores.Contains(FetchChoreRef(placer)))
            {
                FetchChoreRef(placer) = spare;
            }

            return best != null && !anyReachable;
        }

        // Only the spare's own source reports reachability changes, so look again while nothing is reachable.
        private static void RetryLater(CancellableMove placer, PlacerState state)
        {
            if (state.RetryScheduled)
            {
                return;
            }

            state.RetryScheduled = true;
            GameScheduler.Instance.Schedule("MoveToTogether.Retry", 1f, _ =>
            {
                state.RetryScheduled = false;
                Rebuild(placer);
            });
        }

        private static bool IsAvailable(PlacerState state, GameObject source, int placerCell)
        {
            var pickupable = source.GetComponent<Pickupable>();
            if (pickupable == null || pickupable.storage != null || Grid.PosToCell(source) == placerCell)
            {
                return false;
            }

            // A critter has nothing to reserve: it is taken as soon as somebody works on it.
            return IsCritter(source)
                ? !state.Chores.Any(c => c.driver != null && SourceOf(c) == source)
                : pickupable.UnreservedFetchAmount > 0f;
        }

        private static bool IsCritter(GameObject source)
        {
            return Movable.IsCritterPickupable(source);
        }

        private static bool IsReachable(GameObject source)
        {
            return MinionGroupProber.Get().IsReachable(Grid.PosToCell(source), OffsetGroups.Standard);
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

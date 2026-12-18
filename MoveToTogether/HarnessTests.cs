#if DEBUG
// In-game tests run by Gravitas.TestHarness:
//   python Gravitas.TestProbe/probe.py run --project <this repo> --tests '{"tags":["movetotogether"]}'
// Needs HarnessDllPath in Local.Build.props.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Gravitas.TestHarness;
using HarmonyLib;
using UnityEngine;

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

        private static void Log(string text) => Debug.Log("[MTT] " + text);

        // Cells a duplicant can stand in, nearest to the start first, with nothing lying in them.
        private static List<int> FloorCells(int count)
        {
            var home = Arrange.HomeCell();
            var (hx, hy) = Arrange.XY(home);
            var cells = new List<int>();
            for (var r = 0; r <= 40 && cells.Count < count; r++)
            for (var dx = -r; dx <= r; dx++)
            for (var dy = -r; dy <= r; dy++)
            {
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                var cell = Grid.XYToCell(hx + dx, hy + dy);
                if (cells.Count >= count || !Grid.IsValidCell(cell) || Grid.Solid[cell]) continue;
                if (!Grid.Solid[Grid.CellBelow(cell)] || !MinionGroupProber.Get().IsReachable(cell)) continue;
                if (Grid.Objects[cell, (int)ObjectLayer.Pickupables] != null) continue;
                cells.Add(cell);
            }

            return cells;
        }

        private static List<Chore> ChoresOf(GameObject placer)
        {
            return GlobalChoreProvider.Instance.choreWorldMap.TryGetValue(placer.GetMyParentWorldId(), out var all)
                ? all.Where(c => !c.isNull && c.gameObject == placer).ToList()
                : new List<Chore>();
        }

        private static void AllWork()
        {
            // Chunks left by earlier tests would use up the few floor cells.
            foreach (var chunk in Object.FindObjectsOfType<Pickupable>()
                         .Where(p => p != null && p.storage == null && p.GetComponent<KPrefabID>().PrefabTag == new Tag("SandStone"))
                         .ToList())
                Util.KDestroyGameObject(chunk.gameObject);

            foreach (var schedule in ScheduleManager.Instance.GetSchedules())
                for (var i = 0; i < schedule.GetBlocks().Count; i++)
                    schedule.SetBlockGroup(i, Db.Get().ScheduleGroups.Worktime);
        }

        /// <summary>Spawns <paramref name="count" /> chunks on the floor; the last cell returned is the destination.</summary>
        private static IEnumerator Scene(int count, List<Movable> movables, List<int> destination)
        {
            AllWork();
            var cells = FloorCells(count + 1);
            Check.AtLeast(Mathf.Min(count, 8) + 1, cells.Count, "floor cells near the start");
            destination.Add(cells[0]);
            var items = cells.Skip(1).Select(c => Arrange.SpawnElement(SimHashes.SandStone, c, 50f)).ToList();
            yield return Wait.Ticks(5);
            movables.AddRange(items.Where(i => i != null).Select(i => i.GetComponent<Movable>()));
        }

        // One order per frame, as a player gives them: orders to the same cell then share one placer.
        private static IEnumerator Order(List<Movable> movables, int destination)
        {
            foreach (var movable in movables)
            {
                movable.MoveToLocation(destination);
                yield return null;
            }

            yield return Wait.Ticks(2);
        }

        [HarnessTest(Name = "movetotogether.a_cancel_order", Tags = "movetotogether")]
        public static IEnumerator CancelOrder()
        {
            var movables = new List<Movable>();
            var destination = new List<int>();
            yield return Scene(3, movables, destination);
            yield return Order(movables, destination[0]);
            var placer = movables[0].StorageProxy.gameObject;
            placer.GetComponent<CancellableMove>().CancelAll();
            yield return Wait.Ticks(2);
            Check.True(placer == null, "the placer is still there after cancelling");
            Check.NoLogErrors();
        }

        [HarnessTest(Name = "movetotogether.b_single_item", Tags = "movetotogether", TimeoutSeconds = 300)]
        public static IEnumerator SingleItem()
        {
            var movables = new List<Movable>();
            var destination = new List<int>();
            yield return Scene(1, movables, destination);
            var item = movables[0].gameObject;
            yield return Order(movables, destination[0]);
            var placer = movables[0].StorageProxy.gameObject;
            for (var step = 0; step < 120 && placer != null; step++) yield return Wait.Seconds(1f, 3);
            Check.True(placer == null, "the move order did not finish");
            Check.True(item == null || Grid.PosToCell(item) == destination[0], "the item is not at the destination");
            Check.NoLogErrors();
        }

        // One pile far heavier than a duplicant can carry: several of them have to share it.
        [HarnessTest(Name = "movetotogether.d_big_pile", Tags = "movetotogether", TimeoutSeconds = 600)]
        public static IEnumerator BigPile()
        {
            AllWork();
            var cells = FloorCells(9);
            var source = Arrange.SpawnElement(SimHashes.SandStone, cells[cells.Count - 1], 2000f);
            yield return Wait.Ticks(5);
            var movable = source.GetComponent<Movable>();
            var destination = cells[0];
            yield return Order(new List<Movable> { movable }, destination);
            var placer = movable.StorageProxy.gameObject;

            var maxChores = 0;
            var maxDrivers = 0;
            for (var step = 0; step < 300 && placer != null; step++)
            {
                yield return Wait.Seconds(1f, 3);
                if (placer == null) break;
                var chores = ChoresOf(placer);
                maxChores = Mathf.Max(maxChores, chores.Count);
                maxDrivers = Mathf.Max(maxDrivers, chores.Count(c => c.driver != null));
            }

            Log($"bigPile maxChores={maxChores} maxDrivers={maxDrivers} placerGone={placer == null}");
            Check.True(placer == null, "the move order did not finish");
            Check.AtLeast(2, maxDrivers, "duplicants working on one pile");
            Check.NoLogErrors();
        }

        private static bool IsEmpty(int cell)
        {
            return Grid.IsValidCell(cell) && !Grid.Solid[cell] && Grid.Objects[cell, (int)ObjectLayer.Building] == null &&
                   Grid.Objects[cell, (int)ObjectLayer.Pickupables] == null &&
                   Grid.Objects[cell, (int)ObjectLayer.Minion] == null;
        }

        // Runs last: it leaves a block of granite behind.
        // The first item ordered is walled in: the spare chore must not sit on it and hold up the others.
        [HarnessTest(Name = "movetotogether.z_unreachable_item", Tags = "movetotogether", TimeoutSeconds = 600)]
        public static IEnumerator UnreachableItem()
        {
            AllWork();
            yield return null;
            // A one-cell bubble inside a block of granite: nobody can get at what lies there.
            var (hx, hy) = Arrange.XY(Arrange.HomeCell());
            var cell = -1;
            for (var r = 8; r <= 80 && cell < 0; r++)
            for (var dx = -r; dx <= r && cell < 0; dx++)
            for (var dy = -r; dy <= r && cell < 0; dy++)
            {
                var c = Grid.XYToCell(hx + dx, hy + dy);
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r || !Grid.IsValidCell(c)) continue;
                if (Enumerable.Range(-3, 7).All(x => Enumerable.Range(-3, 7)
                        .All(y => IsEmpty(Grid.OffsetCell(c, x, y)))))
                    cell = c;
            }

            Check.True(cell >= 0, "no empty area near the start");
            for (var x = -3; x <= 3; x++)
            for (var y = -3; y <= 3; y++)
                if (x != 0 || y != 0)
                    Arrange.SetElement(Grid.OffsetCell(cell, x, y), SimHashes.Granite, 1000f, 293.15f);
            var free = FloorCells(6);
            Check.AtLeast(4, free.Count, "floor cells near the start");
            var destination = new List<int> { free[0] };
            yield return Wait.Ticks(5);
            var spawned = new[] { cell }.Concat(free.Skip(1))
                .Select(c => Arrange.SpawnElement(SimHashes.SandStone, c, 50f)).ToList();
            yield return Wait.Ticks(10);
            var movables = spawned.Select(i => i.GetComponent<Movable>()).ToList();
            Check.False(MinionGroupProber.Get().IsReachable(cell, OffsetGroups.Standard), "the walled item is still reachable");
            yield return Order(movables, destination[0]);
            var placer = movables[0].StorageProxy.gameObject;
            var others = movables.Skip(1).Select(m => m.gameObject).ToList();
            bool Arrived(GameObject i) => i == null || Grid.PosToCell(i) == destination[0];
            for (var step = 0; step < 200 && !others.All(Arrived); step++) yield return Wait.Seconds(1f, 3);
            Log($"unreachable: walledReachable={MinionGroupProber.Get().IsReachable(cell, OffsetGroups.Standard)} " +
                $"others={others.Count(Arrived)}/{others.Count}");
            Check.True(others.All(Arrived), "items behind an unreachable one were not moved");
            if (placer != null) placer.GetComponent<CancellableMove>().CancelAll();
            yield return Wait.Ticks(2);
            Check.NoLogErrors();
        }

        [HarnessTest(Name = "movetotogether.f_cancel_while_working", Tags = "movetotogether", TimeoutSeconds = 300)]
        public static IEnumerator CancelWhileWorking()
        {
            var movables = new List<Movable>();
            var destination = new List<int>();
            yield return Scene(10, movables, destination);
            yield return Order(movables, destination[0]);
            var placer = movables[0].StorageProxy.gameObject;
            for (var step = 0; step < 60 && ChoresOf(placer).Count(c => c.driver != null) < 2; step++)
                yield return Wait.Ticks(2);
            Check.AtLeast(2, ChoresOf(placer).Count(c => c.driver != null), "duplicants working before cancelling");
            // one item first, then the whole order
            var last = movables[movables.Count - 1];
            last.StorageProxy.GetComponent<CancellableMove>().OnCancel(last);
            yield return Wait.Ticks(5);
            Check.True(placer != null, "cancelling one item ended the whole order");
            placer.GetComponent<CancellableMove>().CancelAll();
            yield return Wait.Ticks(5);
            Check.True(placer == null, "the placer is still there after cancelling");
            Check.NoLogErrors();
        }

        [HarnessTest(Name = "movetotogether.c_many_items", Tags = "movetotogether", TimeoutSeconds = 600)]
        public static IEnumerator ManyItemsOneDestination()
        {
            var movables = new List<Movable>();
            var destination = new List<int>();
            yield return Scene(20, movables, destination);
            var items = movables.Select(m => m.gameObject).ToList();
            yield return Order(movables, destination[0]);
            var placer = movables[0].StorageProxy.gameObject;
            var placers = movables.Where(m => m != null && m.StorageProxy != null).Select(m => m.StorageProxy).Distinct().Count();

            var chores = ChoresOf(placer);
            var maxChores = chores.Count;
            var maxDrivers = chores.Count(c => c.driver != null);
            var maxIdle = chores.Count - maxDrivers;
            Log($"items={movables.Count} placers={placers} dupes={Find.Duplicants().Count} chores={chores.Count} drivers={maxDrivers}");

            for (var step = 0; step < 400 && placer != null; step++)
            {
                yield return Wait.Seconds(1f, 3);
                if (placer == null) break;
                chores = ChoresOf(placer);
                var drivers = chores.Count(c => c.driver != null);
                maxChores = Mathf.Max(maxChores, chores.Count);
                maxDrivers = Mathf.Max(maxDrivers, drivers);
                maxIdle = Mathf.Max(maxIdle, chores.Count - drivers);
                if (step % 20 == 0) Log($"t={step}s chores={chores.Count} drivers={drivers}");
            }

            var delivered = items.Count(i => i == null || Grid.PosToCell(i) == destination[0]);
            Log($"maxChores={maxChores} maxDrivers={maxDrivers} maxIdle={maxIdle} delivered={delivered}/{items.Count} placerGone={placer == null}");
            Check.True(placer == null, "the move order did not finish");
            Check.AtLeast(2, maxDrivers, "duplicants working at the same time");
            Check.True(maxIdle <= 1, "unassigned move chores piled up: " + maxIdle);
            Check.NoLogErrors();
        }
    }
}
#endif

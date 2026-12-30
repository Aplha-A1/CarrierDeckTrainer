// Build only via tests/TestGround.ps1. This Game uses synthetic keys into local objects.
// It has no OS handles, Unity libraries, network, files, or access to other processes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CarrierDeckTrainer
{
    internal sealed class Game
    {
        internal sealed class Agent
        {
            internal long Member, Wrapper, Native, Handle;
            internal int InstanceId;
            internal float Base;
            internal long Original { get { return Pair(4, Base); } }
        }

        internal sealed class Person
        {
            internal long Key, Wrapper, Native, Handle, Record, Target, Value;
            internal int Id;
            internal bool Alive = true, Listed = true, Identifiable = true, Valid = true, Moving;
            internal float Basis, Distance = 40, VX, VZ, GoalX;
            internal float Acceleration { get { return BitConverter.ToSingle(BitConverter.GetBytes(Value), 0); } }
            internal float Speed { get { return BitConverter.ToSingle(BitConverter.GetBytes(Value), 4); } }
            internal bool Restored { get { return Value == Pair(4, Basis); } }
        }

        internal readonly List<Person> Members = new List<Person>();
        internal bool Manager = true, Available = true, Current = true, Paused;
        internal int Changes, Searches;
        internal long Header = 2;
        internal const long Table = 3;
        internal long Scene { get { return 1; } }
        internal bool MissNextConfirmation, RefuseNext;
        internal Action<Person> BeforeTune;

        internal static long Pair(float acceleration, float speed)
        {
            byte[] pair = BitConverter.GetBytes(acceleration).Concat(BitConverter.GetBytes(speed)).ToArray();
            return BitConverter.ToInt64(pair, 0);
        }

        internal Person Add(float basis)
        {
            long key = (Members.Count + 1) * 1000L;
            var person = new Person {
                Key = key, Wrapper = key + 100, Native = key + 200, Handle = key + 300,
                Record = key + 400, Id = Members.Count + 1, Basis = basis, Value = Pair(4, basis)
            };
            Members.Add(person);
            return person;
        }

        private Person Get(long member) { return Members.Single(x => x.Key == member); }
        private Exception Unexpected(string name) { return new InvalidOperationException("Unexpected fake field: " + name); }
        internal long Instance(string name)
        {
            if (name != "CrewManager") throw Unexpected(name);
            return Manager ? 5 : 0;
        }
        internal long[] Items(long manager, string field)
        {
            if (manager != 5 || field != "_crewMembers") throw Unexpected(field);
            return Members.Where(x => x.Listed).Select(x => x.Key).ToArray();
        }
        internal long FindCrowd(long[] members) { Searches++; return Available && members.Length > 0 ? Header : 0; }
        internal long Crowd(long header) { return Available && header == Header ? Table : 0; }
        internal bool Is(long member, string type) { return type == "CrewMember" && Get(member).Listed; }
        internal bool Flag(long member, string field)
        {
            if (member == Scene && field == "_isGamePaused") return Paused;
            if (field == "_isNavmeshAgentMoving") return Get(member).Moving;
            throw Unexpected(field);
        }
        internal long Link(long member, string field)
        {
            if (field == "_target") return Get(member).Target;
            if (field == "_navMeshAgent") return Get(member).Wrapper;
            throw Unexpected(field);
        }
        internal long Ptr(long key)
        {
            foreach (var x in Members)
            {
                if (key == x.Key + 16) return x.Alive ? x.Key + 1 : 0;
                if (key == x.Wrapper + 16) return x.Native;
                if (key == x.Native + 0x60) return x.Handle;
                if (key == x.Record) return x.Value;
            }
            throw Unexpected("Ptr " + key);
        }
        internal int Int(long key) { return Members.Single(x => key == x.Native + 8).Id; }
        internal float Single(long key)
        {
            foreach (var x in Members)
            {
                if (key == x.Record - 336 || key == x.Record - 328 || key == x.Record - 316) return 0;
                if (key == x.Record - 324) return x.GoalX;
                if (key == x.Record + 312) return x.Distance;
                if (key == x.Record + 300) return x.VX;
                if (key == x.Record + 308) return x.VZ;
            }
            throw Unexpected("Single " + key);
        }
        internal Agent Identify(long member)
        {
            var x = Get(member);
            return !x.Identifiable ? null : new Agent {
                Member = member, Wrapper = x.Wrapper, Native = x.Native, Handle = x.Handle, Base = x.Basis, InstanceId = x.Id
            };
        }
        internal long Parameters(long header, long data, Agent agent)
        {
            var x = Get(agent.Member);
            return data == Table && Crowd(header) == data && x.Valid && x.Alive && x.Listed &&
                x.Wrapper == agent.Wrapper && x.Native == agent.Native && x.Id == agent.InstanceId &&
                x.Handle == agent.Handle && x.Basis == agent.Base ? x.Record : 0;
        }
        internal bool Tune(long header, long data, Agent agent, long before, float acceleration, float speed)
        {
            var x = Get(agent.Member);
            if (BeforeTune != null) { var action = BeforeTune; BeforeTune = null; action(x); }
            if (RefuseNext) { RefuseNext = false; return false; }
            long next = Pair(acceleration, speed);
            if (!Current || Parameters(header, data, agent) == 0 || before != x.Value) return false;
            if (next != agent.Original && (Paused || (speed > x.Basis && !x.Moving && x.Target == 0))) return false;
            if (!(speed >= x.Basis && speed <= 90 && acceleration >= 4 && acceleration <= 4096))
                throw Unexpected("Unsafe requested speed or acceleration");
            x.Value = next;
            Changes++;
            if (MissNextConfirmation) { MissNextConfirmation = false; return false; }
            return true;
        }
    }

    internal static class GroundTests
    {
        static int checks;
        static void Check(bool pass, string reason)
        {
            if (!pass) throw new InvalidOperationException(reason);
            checks++;
        }

        static void GroupRoutes()
        {
            var game = new Game();
            var crew = new GroundCrew(game);
            foreach (float basis in new[] { 4.25f, 4.51f, 4.79f, 5f, 5.125f, 5.51f, 5.75f })
                game.Add(basis);
            var standby = game.Add(5.1f);
            Check(crew.Ready() && crew.Update(10) == 0 && game.Changes == 0, "Idle roster");
            var group = game.Members.Take(7).ToArray();
            for (int i = 0; i < group.Length; i++)
            {
                group[i].Moving = i % 2 == 0;
                group[i].Target = i % 2 == 0 ? 0 : i + 100;
            }
            foreach (int rate in new[] { 2, 5, 10, 20, 50, 100, 20, 10, 2, 50, 5 })
            {
                Check(crew.Update(rate) == group.Length && crew.Count == group.Length && !crew.Waiting, "Concurrent paths");
                foreach (var x in group)
                {
                    float wanted = Math.Min(90f, x.Basis * rate);
                    float factor = wanted / x.Basis;
                    Check(x.Speed == wanted && x.Acceleration == 4 * factor * factor, "Independent original speed at " + rate);
                }
                int previous = game.Changes;
                Check(crew.Update(rate) == group.Length && game.Changes == previous && crew.Applied == previous,
                      "No repeat writes or multiplier compounding");
                Check(standby.Restored, "Idle member must not be adjusted");
            }
            var worker = group[1];
            worker.Target = 0; worker.Moving = true;
            Check(crew.Update(5) == 7 && worker.Speed == worker.Basis * 5, "Return with no target");
            worker.Target = 999; worker.Moving = false;
            Check(crew.Update(10) == 7 && worker.Speed == worker.Basis * 10, "Dispatch to another task");
            worker.Target = 0;
            Check(crew.Update(10) == 6 && worker.Restored && crew.Count == 6, "One finishes while six continue");
            var newcomer = game.Add(5.51f);
            newcomer.Moving = true;
            Check(crew.Update(10) == 7 && newcomer.Speed == newcomer.Basis * 10, "Dynamic roster");
            crew.Release();
            Check(crew.Count == 0 && game.Members.All(x => x.Restored), "Every original pair restored exactly");
            Check(crew.Update(2) == 7 && newcomer.Speed == newcomer.Basis * 2, "Re-enable during an active route");
            crew.Release(true);
            Check(crew.Count == 0 && game.Members.All(x => x.Restored), "Final release after re-enable");
        }

        static void BrakingAndShutdown()
        {
            var game = new Game();
            var crew = new GroundCrew(game);
            var x = game.Add(5);
            x.Moving = true;
            Check(crew.Update(10) == 1 && x.Speed == 50 && x.Acceleration == 400, "Start moving");
            x.VX = 8; x.VZ = 9;
            Check(crew.Update(2) == 1 && x.Speed == 10 && x.Acceleration == 400, "Keep braking force while reducing rate");
            x.VX = 6; x.VZ = 7;
            Check(crew.Update(2) == 1 && x.Speed == 10 && x.Acceleration == 16, "Reduce acceleration only once slow enough");
            crew.Release();
            Check(x.Speed == 5 && x.Acceleration == 16 && crew.Count == 1, "Mid-route disable can retain braking");
            int before = game.Changes;
            crew.Release();
            Check(game.Changes == before && crew.Count == 1, "No additional braking write for unchanged velocity");
            Check(crew.Update(5) == 1 && x.Speed == 25 && x.Acceleration == 100, "Re-enable while still braking");
            crew.Release();
            x.VX = 3; x.VZ = 3;
            crew.Release();
            Check(crew.Count == 0 && x.Restored, "Braking complete");
            x.VX = 50; x.VZ = 1;
            crew.Update(10);
            game.Paused = true;
            crew.Release();
            Check(crew.Count == 0 && x.Restored, "Disable during pause");
            game.Paused = false;
            crew.Update(20);
            crew.Release();
            Check(crew.Count == 1 && !x.Restored, "Simulated shutdown starts with pending braking");
            crew.Release(true);
            Check(x.Restored && crew.Count == 0 && x.VX == 50 && x.VZ == 1, "Final release leaves velocity alone");
        }

        static void Approach()
        {
            var game = new Game();
            var crew = new GroundCrew(game);
            var x = game.Add(5);
            x.Target = 50;
            x.Distance = 17;
            Check(crew.Update(100) == 1 && x.Speed == 90, "Long leg speed cap");
            x.Distance = 4;
            Check(crew.Update(100) == 1 && x.Speed == 32, "Approach at four metres");
            x.Distance = 1.125f;
            Check(crew.Update(100) == 1 && x.Speed == 9, "Short final approach");
            x.Distance = 1;
            Check(crew.Update(100) == 0 && crew.Count == 0 && x.Restored && x.Target == 50, "Final metre left to the game");
            foreach (float bad in new[] { 0.99f, 0f, -1f, 1000f, float.NaN, float.PositiveInfinity })
            {
                x.Distance = bad;
                int before = game.Changes;
                Check(crew.Update(100) == 0 && game.Changes == before && x.Restored, "Near or invalid distance");
            }
            x.GoalX = 35; x.Moving = true; x.Distance = float.MaxValue;
            Check(crew.Update(100) == 1 && x.Speed == 30, "Conservative distant route");
            x.GoalX = 0;
            Check(crew.Update(100) == 0 && x.Restored, "No valid destination");
            x.Distance = 12; x.Moving = true;
            crew.Update(50);
            x.Distance = 0.9f; x.VX = 25;
            Check(crew.Update(50) == 0 && x.Speed == x.Basis && x.Acceleration > 4 && crew.Count == 1,
                  "Arrival is not reported active while braking");
            x.VX = 0;
            Check(crew.Update(50) == 0 && x.Restored && crew.Count == 0, "Final approach braking resolved");
        }

        static void OwnershipAndRetry()
        {
            var game = new Game();
            var crew = new GroundCrew(game);
            var x = game.Add(5);
            var y = game.Add(4.4f);
            x.Moving = y.Moving = true;
            long other = Game.Pair(12, 17);
            x.Value = other;
            Check(crew.Update(5) == 1 && crew.Waiting && x.Value == other && y.Speed == y.Basis * 5, "Foreign pair on discovery");
            x.Value = Game.Pair(4, 5);
            Check(crew.Update(5) == 2 && !crew.Waiting, "Retry after external reset");
            x.Value = other;
            Check(crew.Update(10) == 1 && x.Value == other && crew.Count == 1, "Do not claim a modified pair");
            crew.Release(true);
            Check(x.Value == other && y.Restored && crew.Count == 0, "Preserve foreign pair when releasing group");
            x.Value = Game.Pair(4, 5);
            y.Moving = false;
            crew.Update(10);
            x.Value = other;
            crew.Release(true);
            Check(x.Value == other && crew.Count == 0, "External change just before shutdown");
            x.Value = Game.Pair(4, 5);
            game.BeforeTune = p => p.Value = other;
            Check(crew.Update(10) == 0 && crew.Waiting && x.Value == other, "Value changed before commit");
            crew.Release(true);
            Check(crew.Count == 0 && x.Value == other, "Racing change is not rolled back");

            x.Value = Game.Pair(4, 5);
            game.RefuseNext = true;
            Check(crew.Update(10) == 0 && crew.Waiting && x.Restored, "Rejected change remains inactive");
            crew.Release();
            Check(crew.Count == 0 && x.Restored, "Rejected request leaves no residue");
            game.MissNextConfirmation = true;
            Check(crew.Update(10) == 0 && crew.Waiting && x.Speed == 50 && crew.Count == 1, "No green after missing confirmation");
            crew.Release(true);
            Check(crew.Count == 0 && x.Restored, "Recover an unconfirmed change");
            crew.Update(10);
            game.RefuseNext = true;
            crew.Release();
            Check(crew.Count == 1 && x.Speed == 50, "Restore retry retained");
            crew.Release();
            Check(crew.Count == 0 && x.Restored, "Restore retry completed");
        }

        static void Lifetime()
        {
            var game = new Game();
            var crew = new GroundCrew(game);
            var x = game.Add(5);
            x.Moving = true;
            game.Manager = false;
            Check(!crew.Ready(), "Missing crew manager");
            bool unavailable = false;
            try { crew.Update(10); } catch (IOException) { unavailable = true; }
            Check(unavailable && game.Changes == 0, "No work without manager");
            game.Manager = true;
            game.Available = false;
            Check(crew.Update(10) == 0 && crew.Waiting && game.Changes == 0, "Failed discovery");
            Check(crew.Update(10) == 0 && game.Searches == 1, "No immediate rescan on failure");

            game.Available = true;
            crew = new GroundCrew(game);
            x.Identifiable = false;
            Check(crew.Update(10) == 0 && crew.Waiting && game.Changes == 0, "Unidentified member");
            x.Identifiable = true;
            Check(crew.Update(10) == 1 && !crew.Waiting, "Identity established");
            x.Valid = false;
            int before = game.Changes;
            crew.Release();
            Check(crew.Count == 1 && game.Changes == before, "Transient data unavailable");
            x.Valid = true;
            game.Header++;
            crew.Release();
            Check(x.Restored && crew.Count == 0 && game.Searches == 3, "Changed table discovered and safely restored");

            foreach (Action<Game.Person> replace in new Action<Game.Person>[] {
                p => p.Wrapper++, p => p.Native++, p => p.Id++, p => p.Handle++
            })
            {
                crew.Update(5);
                before = game.Changes;
                replace(x);
                x.Basis = x.Basis == 5 ? 4.5f : 5;
                x.Value = Game.Pair(4, x.Basis);
                Check(crew.Update(10) == 0 && game.Changes == before && crew.Count == 0 && x.Restored,
                      "Reused identity cannot inherit pending writes");
                Check(crew.Update(10) == 1 && x.Speed == x.Basis * 10, "Reacquire independently on next poll");
                crew.Release(true);
                Check(x.Restored, "New identity retains its own original speed");
            }
            var y = game.Add(5.5f);
            y.Moving = true;
            Check(crew.Update(10) == 2, "Two tracked crew");
            x.Alive = false;
            y.Listed = false;
            before = game.Changes;
            crew.Release(true);
            Check(crew.Count == 0 && game.Changes == before, "Destroyed and removed agents cannot be written through stale keys");
            var z = game.Add(4.25f);
            z.Target = 25;
            Check(crew.Update(10) == 1, "New member after removal");
            before = game.Changes;
            game.Current = false;
            crew.Release(true);
            Check(game.Changes == before && crew.Count == 1, "Old scene rejects restore and is not reported restored");
            var next = new Game();
            var fresh = next.Add(5.75f);
            var newCrew = new GroundCrew(next);
            Check(newCrew.Count == 0 && newCrew.Applied == 0 && fresh.Restored && next.Changes == 0, "Fresh state after scene change");
            fresh.Moving = true;
            Check(newCrew.Update(5) == 1 && fresh.Speed == fresh.Basis * 5, "New scene uses fresh baseline");
            newCrew.Release(true);
            Check(fresh.Restored && newCrew.Count == 0, "New scene released independently");
        }

        static int Main()
        {
            try
            {
                GroupRoutes();
                BrakingAndShutdown();
                Approach();
                OwnershipAndRetry();
                Lifetime();
                Console.WriteLine("GroundCrew: {0} checks passed. Production Update/Release with in-memory Game only.", checks);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }
    }
}

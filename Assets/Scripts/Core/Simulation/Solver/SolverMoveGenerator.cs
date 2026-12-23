using System;
using System.Collections.Generic;
using GravityPuzzle.Core.Grid;
using GravityPuzzle.Gameplay.Gravity;
using GravityPuzzle.Gameplay.Pieces;

namespace GravityPuzzle.Core.Simulation.Solver
{
    /// <summary>
    /// Finds every resting board one player move away.
    ///
    /// The board settles after every drag step, so taking a piece away can
    /// drop others while it is still held, and that changes where it can go.
    /// Each such board is a "phase" of the drag: the resting board without the
    /// held group. Inside a phase the held group is the only thing that moves.
    ///
    /// Two facts keep this fast without giving up exactness. A held piece can
    /// only hold others back, so if nothing moves with the group gone, nothing
    /// moves wherever it is: the phase is "still" and its reach is a plain
    /// flood fill. Otherwise the board can only react to the group's cells
    /// inside the critical cells, the ones the others would pass through with
    /// the group gone, so positions that cover the same critical cells share
    /// one simulated answer. <see cref="SolverSupportGraph"/> spares most of
    /// those simulations, the ones where nothing would have moved.
    ///
    /// Releases are considered where all of a group rests on the block
    /// lattice, as the release snap leaves it.
    /// </summary>
    public sealed class SolverMoveGenerator
    {
        private const int NoEvent = -1;
        private const int Unusable = -2;
        private const int NoParent = -1;

        private readonly SolverBoard board;
        private readonly SolverPieceShape[] shapes;
        private readonly ulong[] blockedRows;
        private readonly ulong[] otherRows;
        private readonly ulong[] obstacleRows;
        private readonly ulong[] closedRows;
        private readonly ulong[] scratchRows;
        private readonly int fineColumns;
        private readonly int fineRows;
        private readonly int stride;

        private readonly SolverSupportGraph originSupports;

        private readonly List<GridGravityMove> moves = new List<GridGravityMove>();
        private readonly List<MapExitEvent> exits = new List<MapExitEvent>();
        private readonly List<int> memberIds = new List<int>();
        private readonly List<int[]> groups = new List<int[]>();
        private readonly bool[] groupedSlots;

        private readonly List<Phase> phases = new List<Phase>();
        private readonly Stack<Phase> freePhases = new Stack<Phase>();
        private readonly List<Node> nodes = new List<Node>();

        // The group being explored.
        private SolverState origin;
        private int[] members;
        private GridCoordinate[] memberCorners;
        private GridCoordinate startCorner;
        private int groupWidth;
        private int groupHeight;
        private bool keepPaths;

        public SolverMoveGenerator(SolverBoard board)
        {
            this.board = board ?? throw new ArgumentNullException(nameof(board));
            HeadlessLevelData level = board.Level;
            fineColumns = level.FineColumns;
            fineRows = level.FineRows;
            stride = Math.Max(1, level.Subdivisions);
            blockedRows = new ulong[fineRows];
            otherRows = new ulong[fineRows];
            obstacleRows = new ulong[fineRows];
            closedRows = new ulong[fineRows];
            scratchRows = new ulong[fineRows];
            groupedSlots = new bool[level.Pieces.Count];
            shapes = new SolverPieceShape[level.Pieces.Count];
            for (int slot = 0; slot < shapes.Length; slot++)
                shapes[slot] = new SolverPieceShape(level.Pieces[slot].LocalCells);
            for (int index = 0; index < level.BlockedCells.Count; index++)
                blockedRows[level.BlockedCells[index].Y] |= 1UL << level.BlockedCells[index].X;
            originSupports = new SolverSupportGraph(board, shapes, blockedRows);
        }

        /// <summary>Settles that ran into the resolver's loop guard; their moves were dropped.</summary>
        public int UnusableSettleCount { get; private set; }

        /// <summary>
        /// Appends every board reachable in one move, in a fixed order. The
        /// same board can appear more than once.
        /// </summary>
        public void Generate(SolverState state, List<SolverSuccessor> results)
        {
            keepPaths = false;
            CollectGroups(state);
            for (int index = 0; index < groups.Count; index++)
                Explore(state, groups[index], results);
        }

        /// <summary>
        /// Finds the shortest drag that turns one board into another with the
        /// given piece and release point, as <see cref="Generate"/> reported it.
        /// </summary>
        public bool TryFindMove(SolverState from, SolverSuccessor successor, out SolverMove move)
        {
            keepPaths = true;
            move = default;
            CollectGroups(from);
            List<SolverSuccessor> results = new List<SolverSuccessor>();
            for (int index = 0; index < groups.Count; index++)
            {
                if (groups[index][0] != successor.PieceSlot)
                    continue;

                List<int> sourceNodes = new List<int>();
                Explore(from, groups[index], results, sourceNodes);
                for (int result = 0; result < results.Count; result++)
                {
                    if (!results[result].Target.Equals(successor.Target) ||
                        !results[result].State.Equals(successor.State))
                    {
                        continue;
                    }

                    move = new SolverMove(
                        successor.PieceSlot,
                        SolverBoard.GetAnchor(from.Words[successor.PieceSlot]),
                        successor.Target,
                        CollectPath(sourceNodes[result]));
                    return true;
                }
            }

            return false;
        }

        private void CollectGroups(SolverState state)
        {
            groups.Clear();
            Array.Clear(groupedSlots, 0, groupedSlots.Length);
            board.Restore(state);
            SimulationBoardState live = board.Simulator.State;
            IReadOnlyList<PieceModel> pieces = live.Snapshot.Pieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                if (groupedSlots[live.GetSlot(pieces[index].Id)] || !board.Simulator.CanBeginDrag(pieces[index]))
                    continue;

                live.Joints.CollectGroupMembers(pieces[index].Id, memberIds);
                int[] group = new int[memberIds.Count];
                for (int member = 0; member < group.Length; member++)
                {
                    group[member] = live.GetSlot(memberIds[member]);
                    groupedSlots[group[member]] = true;
                }

                groups.Add(group);
            }

            if (groups.Count > 0)
                originSupports.Build();
        }

        private void Explore(
            SolverState state,
            int[] group,
            List<SolverSuccessor> results,
            List<int> sourceNodes = null)
        {
            BeginGroup(state, group);
            nodes.Clear();
            GetOrAddPhase(Lift(state.Words));
            nodes.Add(new Node(0, startCorner, NoParent));
            for (int index = 0; index < nodes.Count; index++)
            {
                Phase phase = phases[nodes[index].Phase];
                if (phase.IsVisited(nodes[index].Corner))
                    continue;

                int firstResult = results.Count;
                if (phase.IsStill && !keepPaths)
                    Flood(nodes[index], phase, results);
                else
                    Step(index, phase, results);

                for (int result = firstResult; sourceNodes != null && result < results.Count; result++)
                    sourceNodes.Add(index);
            }

            for (int index = 0; index < phases.Count; index++)
                freePhases.Push(phases[index]);
            phases.Clear();
        }

        private void BeginGroup(SolverState state, int[] group)
        {
            origin = state;
            members = group;
            memberCorners = new GridCoordinate[group.Length];
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = int.MinValue;
            int maxY = int.MinValue;
            for (int index = 0; index < group.Length; index++)
            {
                SolverPieceShape shape = shapes[group[index]];
                memberCorners[index] = SolverBoard.GetAnchor(state.Words[group[index]]).Offset(shape.Corner);
                minX = Math.Min(minX, memberCorners[index].X);
                minY = Math.Min(minY, memberCorners[index].Y);
                maxX = Math.Max(maxX, memberCorners[index].X + shape.Width);
                maxY = Math.Max(maxY, memberCorners[index].Y + shape.Rows.Length);
            }

            startCorner = new GridCoordinate(minX, minY);
            groupWidth = maxX - minX;
            groupHeight = maxY - minY;
            for (int index = 0; index < group.Length; index++)
                memberCorners[index] = memberCorners[index].Offset(new GridCoordinate(-minX, -minY));
        }

        private SolverState Lift(uint[] words)
        {
            uint[] lifted = (uint[])words.Clone();
            for (int index = 0; index < members.Length; index++)
                lifted[members[index]] = SolverBoard.Lift(lifted[members[index]]);
            return new SolverState(lifted);
        }

        private int GetOrAddPhase(SolverState lifted)
        {
            for (int index = 0; index < phases.Count; index++)
            {
                if (phases[index].Board.Equals(lifted))
                    return index;
            }

            Phase phase = freePhases.Count > 0
                ? freePhases.Pop()
                : new Phase(fineRows, new SolverSupportGraph(board, shapes, blockedRows));
            phase.Begin(lifted);
            phases.Add(phase);
            board.Restore(lifted);
            CollectOtherRows();
            FindFreeCorners(phase);
            Array.Clear(closedRows, 0, closedRows.Length);
            board.Simulator.State.RevealAreas.AddClosedAreas(closedRows);
            FindMobility(phase);
            phase.IsStill = !phase.ReactsInAreas && phase.Mobility.IsNone || IsStillWithoutGroup(phase);
            return phases.Count - 1;
        }

        private void FindMobility(Phase phase)
        {
            // Content that leaves its own closed Box changes the board by itself.
            HeadlessRevealAreas areas = board.Simulator.State.RevealAreas;
            phase.ReactsInAreas = areas.HasUncoveredClosedElevator();
            for (int index = 0; index < members.Length; index++)
                phase.ReactsInAreas |= areas.IsHeldByClosedBox(members[index]);

            // The first phase is the origin without the group, which the
            // origin's graph can answer for every group.
            phase.Supports = originSupports;
            if (phases.Count > 1)
            {
                phase.Supports = phase.OwnSupports;
                phase.Supports.Build();
            }

            phase.Mobility = phase.Supports.FindMobility(members);
        }

        private void CollectOtherRows()
        {
            Array.Copy(blockedRows, otherRows, fineRows);
            SimulationBoardState live = board.Simulator.State;
            IReadOnlyList<PieceModel> pieces = live.Snapshot.Pieces;
            for (int index = 0; index < pieces.Count; index++)
            {
                if (pieces[index].IsOnBoard)
                    AddCells(otherRows, live.GetSlot(pieces[index].Id), pieces[index].Anchor);
            }
        }

        private void AddCells(ulong[] rows, int slot, GridCoordinate anchor)
        {
            GridCoordinate corner = anchor.Offset(shapes[slot].Corner);
            shapes[slot].AddTo(rows, corner.X, corner.Y);
        }

        // The many-targets-at-once form of DragMoveResolver.CanMoveSelectionBy.
        private void FindFreeCorners(Phase phase)
        {
            ulong allColumns = LowBits(fineColumns - groupWidth + 1);
            for (int y = 0; y + groupHeight <= fineRows; y++)
                phase.Free[y] = allColumns;

            for (int index = 0; index < members.Length; index++)
            {
                Array.Copy(otherRows, obstacleRows, fineRows);
                board.Simulator.State.RevealAreas.AddClosedCells(members[index], obstacleRows);
                for (int y = 0; y + groupHeight <= fineRows; y++)
                {
                    phase.Free[y] = shapes[members[index]].RemoveCollisions(
                        phase.Free[y],
                        obstacleRows,
                        memberCorners[index].X,
                        y + memberCorners[index].Y);
                }
            }
        }

        /// <summary>
        /// Settles the board without the group. When something moves, records
        /// the critical cells. The live board is no longer the phase afterwards.
        /// </summary>
        private bool IsStillWithoutGroup(Phase phase)
        {
            Array.Copy(closedRows, phase.Critical, fineRows);
            if (!TrySettle())
            {
                for (int y = 0; y < fineRows; y++)
                    phase.Critical[y] = ulong.MaxValue;
                return false;
            }

            if (moves.Count == 0 && exits.Count == 0 && !phase.ReactsInAreas)
                return true;

            for (int index = 0; index < moves.Count; index++)
            {
                int slot = board.Simulator.State.GetSlot(moves[index].PieceId);
                for (int y = moves[index].ToAnchor.Y; y <= moves[index].FromAnchor.Y; y++)
                    AddCells(phase.Critical, slot, new GridCoordinate(moves[index].ToAnchor.X, y));
            }

            for (int index = 0; index < exits.Count; index++)
                AddDropColumns(phase.Critical, board.Simulator.State.GetSlot(exits[index].PieceId), exits[index].ExitAnchor);
            return false;
        }

        private void AddDropColumns(ulong[] rows, int slot, GridCoordinate anchor)
        {
            GridCoordinate corner = anchor.Offset(shapes[slot].Corner);
            ulong columns = 0;
            for (int y = corner.Y + shapes[slot].Rows.Length - 1; y >= 0; y--)
            {
                if (y >= corner.Y)
                    columns |= shapes[slot].Rows[y - corner.Y] << corner.X;
                rows[y] |= columns;
            }
        }

        private bool TrySettle()
        {
            moves.Clear();
            exits.Clear();
            board.Simulator.Settle(moves, exits, out bool hitLimit);
            if (hitLimit)
                UnusableSettleCount++;
            return !hitLimit;
        }

        /// <summary>Takes in everything the group can reach in a still phase and adds its resting releases.</summary>
        private void Flood(Node seed, Phase phase, List<SolverSuccessor> results)
        {
            Array.Clear(scratchRows, 0, scratchRows.Length);
            scratchRows[seed.Corner.Y] = 1UL << seed.Corner.X;
            int lowest = seed.Corner.Y;
            int highest = seed.Corner.Y;
            bool grew = true;
            while (grew)
            {
                grew = false;
                for (int y = lowest; y <= highest; y++)
                    grew |= SpreadRow(phase, y, ref highest, ref lowest);
                for (int y = highest; y >= lowest; y--)
                    grew |= SpreadRow(phase, y, ref highest, ref lowest);
            }

            for (int y = lowest; y <= highest; y++)
            {
                ulong added = scratchRows[y] & ~phase.Visited[y];
                phase.Visited[y] |= added;
                if (!IsOnLattice(y - startCorner.Y, isHorizontal: false))
                    continue;

                for (int x = 0; added != 0; x++, added >>= 1)
                {
                    if ((added & 1) != 0)
                        AddRelease(phase, new GridCoordinate(x, y), results);
                }
            }
        }

        private bool SpreadRow(Phase phase, int y, ref int highest, ref int lowest)
        {
            ulong free = phase.Free[y];
            ulong row = scratchRows[y];
            if (y > 0)
                row |= scratchRows[y - 1] & free;
            if (y + 1 < fineRows)
                row |= scratchRows[y + 1] & free;
            ulong before;
            do
            {
                before = row;
                row |= (row << 1 | row >> 1) & free;
            }
            while (row != before);

            bool changed = row != scratchRows[y];
            scratchRows[y] = row;
            if (y == highest && y + 1 < fineRows && (row & phase.Free[y + 1]) != 0)
                highest++;
            if (y == lowest && y > 0 && (row & phase.Free[y - 1]) != 0)
                lowest--;
            return changed;
        }

        /// <summary>Visits one position, letting the board react to it, and queues its neighbours.</summary>
        private void Step(int nodeIndex, Phase phase, List<SolverSuccessor> results)
        {
            Node node = nodes[nodeIndex];
            phase.Visited[node.Corner.Y] |= 1UL << node.Corner.X;
            if (!phase.IsStill)
            {
                int next = GetReaction(node, phase);
                if (next != NoEvent)
                {
                    if (next != Unusable)
                        nodes.Add(new Node(next, node.Corner, node.Parent, node.Step));
                    return;
                }
            }

            if (IsOnLattice(node.Corner.Y - startCorner.Y, isHorizontal: false))
                AddRelease(phase, node.Corner, results);

            Queue(nodeIndex, phase, new GridCoordinate(0, -1));
            Queue(nodeIndex, phase, new GridCoordinate(-1, 0));
            Queue(nodeIndex, phase, new GridCoordinate(1, 0));
            Queue(nodeIndex, phase, new GridCoordinate(0, 1));
        }

        private void Queue(int parent, Phase phase, GridCoordinate step)
        {
            GridCoordinate corner = nodes[parent].Corner.Offset(step);
            if (corner.X >= 0 && corner.X < fineColumns && corner.Y >= 0 && corner.Y < fineRows &&
                (phase.Free[corner.Y] >> corner.X & 1) != 0 && !phase.IsVisited(corner))
            {
                nodes.Add(new Node(nodes[parent].Phase, corner, parent, step));
            }
        }

        /// <summary>The phase the board changes to with the group held here, or <see cref="NoEvent"/>.</summary>
        private int GetReaction(Node node, Phase phase)
        {
            ulong signature = GetCriticalSignature(node.Corner, phase);
            if (phase.Reactions.TryGetValue(signature, out int known))
                return known;

            // The signature left the group's cells in scratchRows.
            if (!phase.ReactsInAreas &&
                phase.Supports.HoldsEverything(phase.Mobility, scratchRows, node.Corner.Y, groupHeight))
            {
                phase.Reactions.Add(signature, NoEvent);
                return NoEvent;
            }

            int reaction = Unusable;
            PlaceGroup(phase, node.Corner, isHeld: true);
            if (TrySettle())
            {
                SolverState settled = Lift(board.Capture().Words);
                reaction = settled.Equals(phase.Board) ? NoEvent : GetOrAddPhase(settled);
            }

            phase.Reactions.Add(signature, reaction);
            return reaction;
        }

        private ulong GetCriticalSignature(GridCoordinate corner, Phase phase)
        {
            Array.Clear(scratchRows, 0, scratchRows.Length);
            AddGroup(scratchRows, corner);
            ulong signature = 14695981039346656037UL;
            for (int y = corner.Y; y < corner.Y + groupHeight; y++)
            {
                ulong covered = scratchRows[y] & phase.Critical[y];
                if (covered == 0)
                    continue;

                unchecked
                {
                    signature = (signature ^ covered) * 1099511628211UL;
                    signature = (signature ^ signature >> 31 ^ (ulong)y) * 1099511628211UL;
                }
            }

            return signature;
        }

        private void AddGroup(ulong[] rows, GridCoordinate corner)
        {
            for (int index = 0; index < members.Length; index++)
                shapes[members[index]].AddTo(rows, corner.X + memberCorners[index].X, corner.Y + memberCorners[index].Y);
        }

        private void AddRelease(Phase phase, GridCoordinate corner, List<SolverSuccessor> results)
        {
            if (!IsOnLattice(corner.X - startCorner.X, isHorizontal: true))
                return;

            GridCoordinate delta = new GridCoordinate(corner.X - startCorner.X, corner.Y - startCorner.Y);
            bool isStart = delta.X == 0 && delta.Y == 0;
            if (isStart && phase == phases[0])
                return;

            SolverState settled;
            if (phase.IsStill)
            {
                // It would only fall to the next lattice row, which is its own release.
                if (CanDropToNextRow(phase, corner))
                    return;

                // Off the shredder nothing at all happens after this release.
                settled = corner.Y > 0 ? Place(phase.Board.Words, delta) : SettleRelease(phase, corner);
            }
            else
            {
                settled = SettleRelease(phase, corner);
            }

            if (settled != null && !settled.Equals(origin))
            {
                GridCoordinate target = SolverBoard.GetAnchor(origin.Words[members[0]]).Offset(delta);
                results.Add(new SolverSuccessor(members[0], target, settled));
            }
        }

        private bool CanDropToNextRow(Phase phase, GridCoordinate corner)
        {
            if (corner.Y < stride)
                return false;

            ulong free = 1UL << corner.X;
            for (int y = corner.Y - 1; y >= corner.Y - stride; y--)
                free &= phase.Free[y];
            return free != 0;
        }

        private SolverState Place(uint[] lifted, GridCoordinate delta)
        {
            uint[] words = (uint[])lifted.Clone();
            for (int index = 0; index < members.Length; index++)
            {
                GridCoordinate start = SolverBoard.GetAnchor(origin.Words[members[index]]);
                words[members[index]] = SolverBoard.PlaceAt(words[members[index]], start.Offset(delta));
            }

            return new SolverState(words);
        }

        private SolverState SettleRelease(Phase phase, GridCoordinate corner)
        {
            PlaceGroup(phase, corner, isHeld: false);
            return TrySettle() ? board.Capture() : null;
        }

        /// <summary>Restores the phase with the group on the board at this position.</summary>
        private void PlaceGroup(Phase phase, GridCoordinate corner, bool isHeld)
        {
            board.Restore(Place(
                phase.Board.Words,
                new GridCoordinate(corner.X - startCorner.X, corner.Y - startCorner.Y)));
            if (!isHeld)
                return;

            for (int index = 0; index < members.Length; index++)
            {
                int pieceId = SolverBoard.GetOrder(phase.Board.Words[members[index]]);
                if (board.Simulator.State.Snapshot.TryGetPiece(pieceId, out PieceModel model))
                    model.TrySetState(PieceState.Dragging);
            }
        }

        private bool IsOnLattice(int delta, bool isHorizontal)
        {
            GridCoordinate start = SolverBoard.GetAnchor(origin.Words[members[0]]);
            return GridReleaseSnapPlanner.IsCanonicalCoordinate((isHorizontal ? start.X : start.Y) + delta, stride);
        }

        private List<GridCoordinate> CollectPath(int nodeIndex)
        {
            List<GridCoordinate> path = new List<GridCoordinate>();
            for (int index = nodeIndex; nodes[index].Parent != NoParent; index = nodes[index].Parent)
                path.Add(nodes[index].Step);
            path.Reverse();
            return path;
        }

        private static ulong LowBits(int count)
        {
            return count >= 64 ? ulong.MaxValue : (1UL << count) - 1;
        }

        /// <summary>One position of the group's lower-left corner in one phase.</summary>
        private readonly struct Node
        {
            public Node(int phase, GridCoordinate corner, int parent, GridCoordinate step = default)
            {
                Phase = phase;
                Corner = corner;
                Parent = parent;
                Step = step;
            }

            public int Phase { get; }
            public GridCoordinate Corner { get; }
            public int Parent { get; }
            public GridCoordinate Step { get; }
        }

        private sealed class Phase
        {
            public Phase(int fineRows, SolverSupportGraph ownSupports)
            {
                OwnSupports = ownSupports;
                Free = new ulong[fineRows];
                Visited = new ulong[fineRows];
                Critical = new ulong[fineRows];
            }

            /// <summary>The board with the group in the player's hand.</summary>
            public SolverState Board { get; private set; }

            /// <summary>Corner positions where the group fits.</summary>
            public ulong[] Free { get; }
            public ulong[] Visited { get; }
            public ulong[] Critical { get; }
            public Dictionary<ulong, int> Reactions { get; } = new Dictionary<ulong, int>();
            public bool IsStill { get; set; }

            /// <summary>True when a closed area can react to where the group is.</summary>
            public bool ReactsInAreas { get; set; }
            public SolverSupportGraph OwnSupports { get; }
            public SolverSupportGraph Supports { get; set; }
            public SolverSupportGraph.Mobility Mobility { get; set; }

            public void Begin(SolverState lifted)
            {
                Board = lifted;
                Array.Clear(Free, 0, Free.Length);
                Array.Clear(Visited, 0, Visited.Length);
                Array.Clear(Critical, 0, Critical.Length);
                Reactions.Clear();
            }

            public bool IsVisited(GridCoordinate corner)
            {
                return (Visited[corner.Y] >> corner.X & 1) != 0;
            }
        }
    }
}

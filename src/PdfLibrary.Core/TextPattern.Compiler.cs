namespace PdfLibrary;

internal static partial class TextPattern
{
    private enum StateKind : byte { Accept, Character, Any, Class, Start, End, Split, Jump }
    private struct State
    {
        internal StateKind Kind;
        internal int Next, Other, Scalar, First, Count;
        internal bool Negated;
    }
    private struct CompileFrame
    {
        internal int Node, Next, Phase, Right, Current, Remaining, Optional, Loop;
    }

    private sealed partial class Engine
    {
        private void Compile(int root)
        {
            CountStates();
            long required = nodes[root].States + nodes[root].Ranges + 1;
            if (required > settings.States) throw budget.Limit("MaxAutomatonStates");
            states = budget.Allocate<State>((int)nodes[root].States + 1);
            compiledRanges = budget.Allocate<Range>((int)nodes[root].Ranges);
            stateCount = 1; states[0] = new() { Kind = StateKind.Accept };
            if (nodeCount >= Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes");
            var stack = budget.Allocate<CompileFrame>(nodeCount + 1);
            int depth = 0, result = 0;
            stack[0] = new() { Node = root, Next = 0 };
            while (depth >= 0)
            {
                budget.Work(4); ref var frame = ref stack[depth]; var node = nodes[frame.Node];
                switch (node.Kind)
                {
                    case NodeKind.Concat:
                        if (frame.Phase == 0)
                        { frame.Phase = 1; Push(node.Right, frame.Next); }
                        else if (frame.Phase == 1)
                        { frame.Phase = 2; Push(node.Left, result); }
                        else depth--;
                        break;
                    case NodeKind.Alternative:
                        if (frame.Phase == 0)
                        { frame.Phase = 1; Push(node.Right, frame.Next); }
                        else if (frame.Phase == 1)
                        { frame.Right = result; frame.Phase = 2; Push(node.Left, frame.Next); }
                        else { result = Emit(new() { Kind = StateKind.Split, Next = result, Other = frame.Right }); depth--; }
                        break;
                    case NodeKind.Repeat:
                        if (frame.Phase == 0)
                        {
                            if (node.Maximum == 0)
                            { result = Emit(new() { Kind = StateKind.Jump, Next = frame.Next }); depth--; break; }
                            if (node.Maximum < 0)
                            {
                                frame.Loop = Emit(new() { Kind = StateKind.Split, Next = -1, Other = frame.Next });
                                frame.Phase = 1; Push(node.Left, frame.Loop);
                            }
                            else
                            {
                                frame.Current = frame.Next; frame.Remaining = node.Maximum;
                                frame.Optional = node.Maximum - node.Minimum; frame.Phase = 2;
                            }
                        }
                        else if (frame.Phase == 1)
                        {
                            states[frame.Loop].Next = result;
                            frame.Current = frame.Loop; frame.Remaining = node.Minimum; frame.Phase = 2;
                        }
                        else if (frame.Phase == 2)
                        {
                            if (frame.Remaining == 0) { result = frame.Current; depth--; }
                            else { frame.Phase = 3; Push(node.Left, frame.Current); }
                        }
                        else
                        {
                            frame.Current = frame.Optional > 0
                                ? Emit(new() { Kind = StateKind.Split, Next = result, Other = frame.Current }) : result;
                            if (frame.Optional > 0) frame.Optional--;
                            frame.Remaining--; frame.Phase = 2;
                        }
                        break;
                    default:
                    {
                        var state = new State { Next = frame.Next, Scalar = node.Scalar,
                            Count = node.Count, Negated = node.Negated };
                        state.Kind = node.Kind switch
                        {
                            NodeKind.Empty => StateKind.Jump, NodeKind.Character => StateKind.Character,
                            NodeKind.Any => StateKind.Any, NodeKind.Class => StateKind.Class,
                            NodeKind.Start => StateKind.Start, NodeKind.End => StateKind.End,
                            _ => throw InvalidSource()
                        };
                        if (node.Kind == NodeKind.Class)
                        {
                            state.First = compiledRangeCount;
                            for (int i = 0; i < node.Count; i++)
                            { budget.Work(1); compiledRanges[compiledRangeCount++] = ranges[node.First + i]; }
                        }
                        result = Emit(state); depth--; break;
                    }
                }
            }
            if (stateCount != states.Length || compiledRangeCount != compiledRanges.Length) throw InvalidSource();
            entry = result; budget.Drop(ref stack); budget.Check();

            void Push(int node, int next)
            {
                budget.Work(1);
                if (++depth >= stack.Length) throw InvalidSource();
                stack[depth] = new() { Node = node, Next = next };
            }
        }

        private int Emit(State state)
        {
            budget.Work(1); if (stateCount >= states.Length) throw InvalidSource();
            states[stateCount] = state; return stateCount++;
        }

        private void CountStates()
        {
            // Nodes were constructed after their children. Saturate intermediate
            // costs, allowing a valid {0} to suppress an otherwise large child.
            for (int i = 0; i < nodeCount; i++)
            {
                budget.Work(8); ref var node = ref nodes[i];
                if (node.Kind is NodeKind.Concat or NodeKind.Alternative)
                {
                    node.States = Plus(nodes[node.Left].States, nodes[node.Right].States);
                    if (node.Kind == NodeKind.Alternative) node.States = Plus(node.States, 1);
                    node.Ranges = Plus(nodes[node.Left].Ranges, nodes[node.Right].Ranges);
                }
                else if (node.Kind == NodeKind.Repeat)
                {
                    if (node.Maximum == 0) { node.States = 1; node.Ranges = 0; continue; }
                    long copies = node.Maximum < 0 ? (long)node.Minimum + 1 : node.Maximum;
                    node.States = Times(nodes[node.Left].States, copies);
                    node.States = Plus(node.States, node.Maximum < 0 ? 1 : node.Maximum - node.Minimum);
                    node.Ranges = Times(nodes[node.Left].Ranges, copies);
                }
                else { node.States = 1; node.Ranges = node.Kind == NodeKind.Class ? node.Count : 0; }
            }
        }
        private long Plus(long first, long second) => Math.Min((long)settings.States + 1, first + second);
        private long Times(long value, long copies)
            => value == 0 || copies == 0 ? 0 : value > settings.States / copies ? (long)settings.States + 1 : value * copies;
    }
}

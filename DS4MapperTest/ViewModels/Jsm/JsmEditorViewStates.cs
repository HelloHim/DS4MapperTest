using System;
using System.Collections.Generic;

namespace DS4MapperTest.ViewModels.Jsm
{
    // Where the caret and the scroll bars were in the JSM editor, per profile.
    public readonly struct JsmEditorViewState
    {
        public JsmEditorViewState(int caretOffset, double verticalOffset, double horizontalOffset)
        {
            CaretOffset = caretOffset;
            VerticalOffset = verticalOffset;
            HorizontalOffset = horizontalOffset;
        }

        public int CaretOffset { get; }
        public double VerticalOffset { get; }
        public double HorizontalOffset { get; }
    }

    // The editor's view state per profile while the app runs, so switching away from a profile and
    // back puts the caret where it was. Keyed by profile id, not by view model: a view model is
    // disposed with its profile, and holding it would keep the whole session alive. Holds at most
    // Capacity profiles, forgetting the one used longest ago.
    public sealed class JsmEditorViewStates
    {
        public const int Capacity = 64;

        private readonly Dictionary<string, LinkedListNode<(string Key, JsmEditorViewState State)>> index =
            new Dictionary<string, LinkedListNode<(string Key, JsmEditorViewState State)>>(StringComparer.Ordinal);
        private readonly LinkedList<(string Key, JsmEditorViewState State)> order = new LinkedList<(string Key, JsmEditorViewState State)>();

        public int Count => index.Count;

        public void Remember(string key, JsmEditorViewState state)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (index.TryGetValue(key, out var node))
            {
                order.Remove(node);
            }
            else if (index.Count >= Capacity)
            {
                index.Remove(order.Last.Value.Key);
                order.RemoveLast();
            }

            index[key] = order.AddFirst((key, state));
        }

        public bool TryRecall(string key, out JsmEditorViewState state)
        {
            state = default;
            if (string.IsNullOrEmpty(key) || !index.TryGetValue(key, out var node)) return false;
            order.Remove(node);
            order.AddFirst(node);
            state = node.Value.State;
            return true;
        }
    }
}

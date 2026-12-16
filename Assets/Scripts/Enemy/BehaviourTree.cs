using System;

namespace EnemyAI
{
    internal enum Status { Failure, Running, Success }

    internal delegate Status Node();

    // Recheck priority from the root every tick so combat can interrupt a running patrol.
    internal static class BehaviourTree
    {
        internal static Node Condition(Func<bool> test) =>
            () => test() ? Status.Success : Status.Failure;

        internal static Node Selector(params Node[] children) => () =>
        {
            foreach (Node child in children)
            {
                Status result = child();
                if (result != Status.Failure)
                    return result;
            }

            return Status.Failure;
        };

        internal static Node Sequence(params Node[] children) => () =>
        {
            foreach (Node child in children)
            {
                Status result = child();
                if (result != Status.Success)
                    return result;
            }

            return Status.Success;
        };
    }
}

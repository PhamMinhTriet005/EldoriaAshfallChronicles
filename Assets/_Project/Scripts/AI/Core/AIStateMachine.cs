using System;

namespace Eldoria.AI
{
    public interface IAIState
    {
        string Name { get; }
        void Enter();
        void Tick(float dt);
        void FixedTick(float fixedDt);
        void Exit();
    }

    public abstract class AIStateBase : IAIState
    {
        public abstract string Name { get; }
        public virtual void Enter() { }
        public virtual void Tick(float dt) { }
        public virtual void FixedTick(float fixedDt) { }
        public virtual void Exit() { }
    }

    /// <summary>
    /// Hierarchical Finite State Machine (HFSM) supporting an active top-level state and optional substate
    /// for GDD §3.4 Tier 2 Squads and Tier 4 Multi-Phase Bosses.
    /// </summary>
    public class AIStateMachine
    {
        public IAIState CurrentState { get; private set; }
        public IAIState CurrentSubState { get; private set; }
        public string CurrentStateName => CurrentState != null ? CurrentState.Name : "None";
        public string CurrentSubStateName => CurrentSubState != null ? CurrentSubState.Name : "None";

        public event Action<string, string> StateChanged;

        public void SetState(IAIState next)
        {
            if (next == null || next == CurrentState) return;
            string prevName = CurrentStateName;
            ClearSubState();
            CurrentState?.Exit();
            CurrentState = next;
            CurrentState.Enter();
            StateChanged?.Invoke(prevName, CurrentStateName);
        }

        public void SetSubState(IAIState sub)
        {
            if (sub == CurrentSubState) return;
            CurrentSubState?.Exit();
            CurrentSubState = sub;
            CurrentSubState?.Enter();
        }

        public void ClearSubState()
        {
            if (CurrentSubState == null) return;
            CurrentSubState.Exit();
            CurrentSubState = null;
        }

        public void Tick(float dt)
        {
            CurrentState?.Tick(dt);
            CurrentSubState?.Tick(dt);
        }

        public void FixedTick(float fixedDt)
        {
            CurrentState?.FixedTick(fixedDt);
            CurrentSubState?.FixedTick(fixedDt);
        }
    }
}

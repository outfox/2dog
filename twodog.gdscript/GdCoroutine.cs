using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Godot;

namespace twodog.GdScript;

// A GDScript call returns its value immediately or exposes a signal until it completes.
// Resume inline on the emitting thread, including nested emissions.
[AsyncMethodBuilder(typeof(GdCoroutine<>))]
public sealed class GdCoroutine<T>
{
    internal T Result = default!;
    internal Action<T>? Complete;
    internal ExceptionDispatchInfo? Error;
    internal bool Finished;

    public static GdCoroutine<T> Create() => new();
    public GdCoroutine<T> Task => this;
    public void Start<TMachine>(ref TMachine machine) where TMachine : IAsyncStateMachine => machine.MoveNext();
    public void SetStateMachine(IAsyncStateMachine machine) { }

    public void AwaitOnCompleted<TAwaiter, TMachine>(ref TAwaiter awaiter, ref TMachine machine)
        where TAwaiter : INotifyCompletion where TMachine : IAsyncStateMachine =>
        awaiter.OnCompleted(machine.MoveNext);

    public void AwaitUnsafeOnCompleted<TAwaiter, TMachine>(ref TAwaiter awaiter, ref TMachine machine)
        where TAwaiter : ICriticalNotifyCompletion where TMachine : IAsyncStateMachine =>
        awaiter.UnsafeOnCompleted(machine.MoveNext);

    public void SetResult(T value)
    {
        Finished = true;
        Result = value;
        var callback = Complete;
        Complete = null;
        callback?.Invoke(value);
    }

    public void SetException(Exception error)
    {
        if (Complete == null) Error = ExceptionDispatchInfo.Capture(error);
        else
        {
            GD.PushError(error.ToString());
            SetResult(default!);
        }
    }
}

public static class GdCoroutine
{
    private static readonly GdCachedName Completed = new("completed");

    public static GdValue AsValue(this GdCoroutine<GdValue> call)
    {
        call.Error?.Throw();
        if (call.Finished) return call.Result;
        var source = new RefCounted();
        source.AddUserSignal(Completed.Value);
        call.Complete = result =>
        {
            using var argument = result.ToVariant();
            source.EmitSignal(Completed.Value, argument);
        };
        return GdValue.From(new Signal(source, Completed.Value));
    }

    public static SignalWait Await(GodotObject? owner, GdValue value) => new(owner, value);

    public static SignalWait AwaitContract(GodotObject owner, GdValue value) => new(owner, value, true);

    private static readonly object StaticOwner = new();
    private static readonly ConditionalWeakTable<object, HashSet<SignalWait>> Pending = new();

    static GdCoroutine()
    {
        if (!typeof(GdCoroutine).Assembly.IsCollectible)
            AppContext.SetData("2dog.gdscript.cancel", (Action)CancelAll);
    }

    private static void CancelAll()
    {
        // A tween can emit its end signal while the scene tree is being dismantled.
        foreach (var pair in Pending) CancelOwner(pair.Key);
    }

    public static void Cancel(GodotObject owner) => CancelOwner(owner);

    private static void CancelOwner(object owner)
    {
        if (!Pending.TryGetValue(owner, out var waits)) return;
        Pending.Remove(owner);
        foreach (var wait in waits) wait.Disconnect();
    }

    public sealed class SignalWait : INotifyCompletion
    {
        private readonly GodotObject? _owner;
        private readonly Signal _signal;
        private GdValue _value;
        private Callable _callback;
        private Action? _resume;

        private readonly bool _contract;
        private bool _cancelled;

        internal SignalWait(GodotObject? owner, GdValue value, bool contract = false)
        {
            _contract = contract;
            _owner = owner;
            _value = value;
            if (value.Kind == GdValueKind.Signal) _signal = value.AsSignal();
            else if (value.AsObject() is { } state && state.IsClass("GDScriptFunctionState"))
                _signal = new Signal(state, Completed.Value);
        }

        public SignalWait GetAwaiter() => this;
        public bool IsCompleted => _signal.Owner == null;
        public GdValue GetResult() => _cancelled ? throw new OperationCanceledException() : _value;

        public void OnCompleted(Action continuation)
        {
            _resume = continuation;
            _callback = GdRuntime.Lambda("resume", 0, Resume);
            var error = _signal.Owner.Connect(_signal.Name, _callback, (uint)GodotObject.ConnectFlags.OneShot);
            if (error != Error.Ok)
                throw new InvalidOperationException($"Unable to await {_signal.Name}: {error}");
            Pending.GetOrCreateValue(_owner ?? StaticOwner).Add(this);
        }

        private GdValue Resume(ReadOnlySpan<GdValue> args)
        {
            var resume = _resume;
            _resume = null;
            if (Pending.TryGetValue(_owner ?? StaticOwner, out var waits)) waits.Remove(this);
            if (resume == null || (_owner != null && !GodotObject.IsInstanceValid(_owner))) return GdValue.Nil;
            _value = args.Length switch
            {
                0 => GdValue.Nil,
                1 => args[0],
                _ => GdValue.From(GdRuntime.RestArray(args)),
            };
            resume();
            return GdValue.Nil;
        }

        internal void Disconnect()
        {
            var resume = _resume;
            _resume = null;
            _cancelled = true;
            if (GodotObject.IsInstanceValid(_signal.Owner) && _signal.Owner.IsConnected(_signal.Name, _callback))
                _signal.Owner.Disconnect(_signal.Name, _callback);
            if (_contract) resume?.Invoke();
        }
    }
}

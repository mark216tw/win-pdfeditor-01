namespace Com.Mark.SimplePdfEditor.Helpers;

public enum InteractionMode
{
    Idle,
    Panning,
    Drawing,
    EditingAnnotation,
    SelectingText,
    GeneratingMosaic,
    RunningOcr
}

public sealed class InteractionStateMachine
{
    public InteractionMode Current { get; private set; } = InteractionMode.Idle;

    public bool IsIdle => Current == InteractionMode.Idle;

    public bool IsPanning => Current == InteractionMode.Panning;

    public bool IsDrawing => Current == InteractionMode.Drawing;

    public bool IsEditingAnnotation => Current == InteractionMode.EditingAnnotation;

    public bool IsSelectingText => Current == InteractionMode.SelectingText;

    public bool IsGeneratingMosaic => Current == InteractionMode.GeneratingMosaic;

    public bool IsRunningOcr => Current == InteractionMode.RunningOcr;

    public bool TryEnter(InteractionMode nextMode)
    {
        if (nextMode == InteractionMode.Idle)
        {
            Current = InteractionMode.Idle;
            return true;
        }

        if (Current != InteractionMode.Idle && Current != nextMode)
        {
            return false;
        }

        Current = nextMode;
        return true;
    }

    public void Exit(InteractionMode expectedMode)
    {
        if (Current == expectedMode)
        {
            Current = InteractionMode.Idle;
        }
    }

    public void Reset()
    {
        Current = InteractionMode.Idle;
    }
}

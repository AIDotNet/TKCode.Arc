using Avalonia;
using Avalonia.Controls;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>
/// Motion and spring damping for <see cref="ManifestoScroll"/>.
/// <para>
/// Scroll progress smoothing, per-word reading-head reveal transforms, per-sentence 20ms-staggered lock presses
/// (94% press rebounding on a damped spring while non-emphasized words settle from highlight to foreground ink), and
/// progressive signature arc-length drawing are driven from one continuous progress signal inside a single custom-drawn
/// surface on Core's <see cref="LiveLoop"/>. ControlTheme transitions cannot express velocity-preserving scroll springs
/// or per-word staggered press curves without allocating per-word visual trees.
/// </para>
/// <para>
/// Under <see cref="ArcMotionLevel.Reduced"/> and <see cref="ArcMotionLevel.Off"/>, scroll progress snaps immediately
/// with zero lag, word offsets, tilts and lock presses are removed, and sentence color settling finishes immediately
/// while words still illuminate faithfully with <see cref="Progress"/> and the signature still draws along its stroke.
/// </para>
/// </summary>
public partial class ManifestoScroll
{
    private static readonly SpringSpec s_scrollSpring = SpringSpec.FromVisual(0.24, 0.0);
    private static readonly SpringSpec s_lockPressSpring = SpringSpec.FromVisual(0.26, 0.16);

    private const double LockStaggerSeconds = 0.020;
    private const double LockPressDownSeconds = 0.085;
    private const double LockColorSettleSeconds = 0.30;
    private const double LockReleaseSettleSeconds = 0.42;

    private LiveLoop _loop = null!;
    private ArcMotionLevel _motionLevel = ArcMotionLevel.Off;
    private double _targetProgress;
    private double _displayProgress;
    private double _progressVelocity;
    private bool[] _sentenceLocked = [];
    private double[] _sentenceLockAge = [];

    /// <summary>Current smoothed progress drawn on screen (equals <see cref="Progress"/> under Reduced/Off motion).</summary>
    internal double DisplayProgress => _displayProgress;

    /// <summary>Whether the <see cref="LiveLoop"/> is currently delivering frames.</summary>
    internal bool IsLoopRunning => _loop.IsRunning;

    /// <summary>Advances motion physics by <paramref name="seconds"/> as one frame would (used by deterministic tests).</summary>
    internal bool AdvanceMotion(double seconds)
    {
        var keepGoing = StepMotion(seconds);
        if (!keepGoing)
        {
            _loop.Stop();
        }
        return keepGoing;
    }

    private bool IsFullMotion => _motionLevel == ArcMotionLevel.Full;

    private void InitializeMotion()
    {
        _loop = new LiveLoop(this, StepMotion) { MinimumLevel = ArcMotionLevel.Full };
        ResourcesChanged += (_, _) => RefreshMotionLevel();
    }

    private void RefreshMotionLevel()
    {
        var next = ArcMotion.GetEffectiveLevel(this);
        if (next == _motionLevel)
        {
            return;
        }
        _motionLevel = next;
        if (!IsFullMotion)
        {
            SnapMotionToTarget(raiseEvents: _isAttached);
            InvalidateSurface();
        }
    }

    private void OnTargetProgressChanged(double target)
    {
        _targetProgress = Math.Clamp(target, 0.0, 1.0);
        RefreshMotionLevel();
        if (!_isAttached || !IsFullMotion)
        {
            SnapMotionToTarget(raiseEvents: _isAttached);
            InvalidateSurface();
            return;
        }
        if (Math.Abs(_displayProgress - _targetProgress) < 1e-6 && Math.Abs(_progressVelocity) < 1e-6)
        {
            UpdateSentenceLocks(dt: 0.0, isFull: true);
            SyncDerivedState(raiseEvents: _isAttached);
            InvalidateSurface();
            return;
        }
        _loop.Start();
    }

    private void SnapMotionIfNeeded()
    {
        RefreshMotionLevel();
        if (!IsFullMotion)
        {
            SnapMotionToTarget(raiseEvents: false);
        }
    }

    private void SnapMotionToTarget(bool raiseEvents)
    {
        _loop.Stop();
        _displayProgress = _targetProgress;
        _progressVelocity = 0.0;
        UpdateSentenceLocks(dt: 0.0, isFull: false);
        SyncDerivedState(raiseEvents);
    }

    private void ResetMotionToZero()
    {
        _loop.Stop();
        _targetProgress = 0.0;
        _displayProgress = 0.0;
        _progressVelocity = 0.0;
        for (var i = 0; i < _sentenceLocked.Length; i++)
        {
            _sentenceLocked[i] = false;
            _sentenceLockAge[i] = 0.0;
        }
    }

    private void StopMotionOnDetach()
    {
        _loop.Stop();
    }

    private void ResizeSentenceLockBuffers(int count)
    {
        _sentenceLocked = count > 0 ? new bool[count] : [];
        _sentenceLockAge = count > 0 ? new double[count] : [];
        UpdateSentenceLocks(dt: 0.0, isFull: false);
    }

    private bool StepMotion(double dt)
    {
        if (!IsFullMotion)
        {
            SnapMotionToTarget(raiseEvents: _isAttached);
            InvalidateSurface();
            return false;
        }

        var clampedDt = Math.Clamp(dt, 0.0, 0.05);
        var progressSettled = true;
        var delta = _displayProgress - _targetProgress;

        if (Math.Abs(delta) > 0.0004 || Math.Abs(_progressVelocity) > 0.002)
        {
            var (displacement, velocity) = SpringSolver.Evaluate(s_scrollSpring, delta, _progressVelocity, clampedDt);
            _displayProgress = Math.Clamp(_targetProgress + displacement, 0.0, 1.0);
            _progressVelocity = velocity;
            if (Math.Abs(_displayProgress - _targetProgress) <= 0.0004 && Math.Abs(_progressVelocity) <= 0.002)
            {
                _displayProgress = _targetProgress;
                _progressVelocity = 0.0;
            }
            else
            {
                progressSettled = false;
            }
        }
        else
        {
            _displayProgress = _targetProgress;
            _progressVelocity = 0.0;
        }

        var locksActive = UpdateSentenceLocks(clampedDt, isFull: true);
        SyncDerivedState(raiseEvents: _isAttached);
        InvalidateSurface();
        return !progressSettled || locksActive;
    }

    private bool UpdateSentenceLocks(double dt, bool isFull)
    {
        var anyLockAnimating = false;
        var count = Math.Min(_slices.Count, _sentenceLocked.Length);
        for (var i = 0; i < count; i++)
        {
            var slice = _slices[i];
            var nowLocked = _displayProgress >= slice.End - 1e-4 || _displayProgress >= _textEnd - 1e-4;
            if (nowLocked)
            {
                var totalLockTime = Math.Max(0, slice.WordCount - 1) * LockStaggerSeconds + LockReleaseSettleSeconds;
                if (!_sentenceLocked[i])
                {
                    _sentenceLocked[i] = true;
                    _sentenceLockAge[i] = isFull ? 0.0 : totalLockTime + 1.0;
                }
                else if (isFull && _sentenceLockAge[i] < totalLockTime)
                {
                    _sentenceLockAge[i] += dt;
                }
                else if (!isFull)
                {
                    _sentenceLockAge[i] = totalLockTime + 1.0;
                }

                if (isFull && _sentenceLockAge[i] < totalLockTime)
                {
                    anyLockAnimating = true;
                }
            }
            else if (_sentenceLocked[i])
            {
                _sentenceLocked[i] = false;
                _sentenceLockAge[i] = 0.0;
            }
        }
        return anyLockAnimating;
    }

    private void SyncDerivedState(bool raiseEvents)
    {
        var count = _slices.Count;
        var oldActive = _activeSentenceIndex;
        var oldComplete = _isSignatureComplete;

        int newActive;
        int newLocked;
        bool newComplete;

        if (count == 0)
        {
            newActive = -1;
            newLocked = 0;
            newComplete = false;
        }
        else
        {
            newLocked = 0;
            newActive = count - 1;
            var foundActive = false;
            for (var i = 0; i < count; i++)
            {
                var locked = _displayProgress >= _slices[i].End - 1e-4 || _displayProgress >= _textEnd - 1e-4;
                if (locked)
                {
                    newLocked++;
                }
                else if (!foundActive)
                {
                    newActive = i;
                    foundActive = true;
                }
            }
            newComplete = HasSignatureSection && _displayProgress >= _signatureEnd - 0.001;
        }

        ActiveSentenceIndex = newActive;
        LockedSentenceCount = newLocked;
        IsSignatureComplete = newComplete;
        PseudoClasses.Set(CompletePseudoClass, newComplete);

        if (newActive != oldActive || newComplete != oldComplete)
        {
            UpdateAccessibility();
        }

        if (!raiseEvents)
        {
            return;
        }

        if (newActive != oldActive)
        {
            var sentence = newActive >= 0 && newActive < _slices.Count ? _slices[newActive].Sentence : null;
            RaiseEvent(new ManifestoSentenceChangedEventArgs(
                ActiveSentenceChangedEvent,
                oldActive,
                newActive,
                sentence,
                newLocked));
        }

        if (newComplete && !oldComplete)
        {
            RaiseEvent(new ManifestoSignatureCompletedEventArgs(
                SignatureCompletedEvent,
                AuthorName,
                AuthorRole));
        }
    }

    /// <summary>
    /// Computes the visual reveal state (illumination, vertical rise, tilt, lock press scale and settle progress) for
    /// a single word at the current <see cref="DisplayProgress"/>. Exposed internally for rendering and verification.
    /// </summary>
    internal WordVisualState ComputeWordState(in SentenceSlice slice, int wordInSentence, double tiltFactor)
    {
        var span = Math.Max(1e-5, slice.End - slice.Start);
        var sentenceProgress = Math.Clamp((_displayProgress - slice.Start) / span, 0.0, 1.0);
        var wordCount = Math.Max(1, slice.WordCount);

        // Rolling reading-head window: several words illuminate simultaneously as reading progress sweeps through.
        var headSpan = Math.Min(0.42, 3.2 / Math.Max(wordCount, 3));
        var wordStart = wordCount <= 1 ? 0.0 : ((double)wordInSentence / (wordCount - 1)) * (1.0 - headSpan);
        var raw = Math.Clamp((sentenceProgress - wordStart) / Math.Max(0.001, headSpan), 0.0, 1.0);
        var eased = EaseOutCubic(raw);

        var isLocked = slice.SentenceIndex < _sentenceLocked.Length && _sentenceLocked[slice.SentenceIndex];
        var full = IsFullMotion;

        var offsetY = full ? WordOffsetY * (1.0 - eased) : 0.0;
        var tiltDegrees = full ? tiltFactor * WordTiltDegrees * (1.0 - eased) : 0.0;
        var pressScale = 1.0;
        var lockSettle = 0.0;

        if (isLocked)
        {
            eased = 1.0;
            offsetY = 0.0;
            tiltDegrees = 0.0;

            if (!full)
            {
                pressScale = 1.0;
                lockSettle = 1.0;
            }
            else
            {
                var age = slice.SentenceIndex < _sentenceLockAge.Length ? _sentenceLockAge[slice.SentenceIndex] : 10.0;
                var localT = age - wordInSentence * LockStaggerSeconds;
                if (localT > 0.0)
                {
                    if (localT <= LockPressDownSeconds)
                    {
                        var downPhase = localT / LockPressDownSeconds;
                        pressScale = 1.0 - 0.06 * Math.Sin(downPhase * (Math.PI * 0.5));
                    }
                    else
                    {
                        var (disp, _) = SpringSolver.Evaluate(s_lockPressSpring, -0.06, 0.0, localT - LockPressDownSeconds);
                        pressScale = 1.0 + disp;
                    }
                    lockSettle = EaseOutCubic(Math.Clamp(localT / LockColorSettleSeconds, 0.0, 1.0));
                }
            }
        }

        return new WordVisualState(eased, isLocked, lockSettle, offsetY, tiltDegrees, pressScale);
    }

    /// <summary>Current normalized draw progress (0..1) of the handwritten signature stroke.</summary>
    internal double SignatureDrawProgress
    {
        get
        {
            if (!HasSignatureSection || _slices.Count == 0)
            {
                return 0.0;
            }
            var span = Math.Max(1e-5, _signatureEnd - _signatureStart);
            return Math.Clamp((_displayProgress - _signatureStart) / span, 0.0, 1.0);
        }
    }

    private double BylineRevealProgress
    {
        get
        {
            if (!HasSignatureSection || _slices.Count == 0)
            {
                return 0.0;
            }
            var span = Math.Max(1e-5, _bylineEnd - _bylineStart);
            return EaseOutCubic(Math.Clamp((_displayProgress - _bylineStart) / span, 0.0, 1.0));
        }
    }

    private static double EaseOutCubic(double t)
    {
        var inv = 1.0 - Math.Clamp(t, 0.0, 1.0);
        return 1.0 - inv * inv * inv;
    }

    /// <summary>Snapshot of one word's computed animation state for a frame.</summary>
    internal readonly record struct WordVisualState(
        double Reveal,
        bool IsLocked,
        double LockSettle,
        double OffsetY,
        double TiltDegrees,
        double PressScale);
}

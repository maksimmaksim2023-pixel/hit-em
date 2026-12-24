using RhythmGame.Models;

namespace RhythmGame.Game;

public enum NoteState
{
    Waiting,    // ещё не нажата
    Holding,    // удержание начато
    Completed,  // успешно сыграна
    Missed      // пропущена
}

public class GameEngine
{
    public class RuntimeNote
    {
        public required Note Data { get; init; }
        public NoteState State { get; set; } = NoteState.Waiting;

        public HitResult StartJudgment { get; set; } = HitResult.None;

        public bool IsBoostNote { get; set; }
    }

    private readonly List<RuntimeNote> _notes;
    private readonly bool[] _laneHeld;
    private readonly RuntimeNote?[] _activeHold;

    public int LaneCount { get; }

    public IReadOnlyList<RuntimeNote> Notes => _notes;

    public int Score { get; private set; }
    public int Combo { get; private set; }
    public int MaxCombo { get; private set; }

    public int CountPerfect { get; private set; }
    public int CountGreat { get; private set; }
    public int CountGood { get; private set; }
    public int CountMiss { get; private set; }

    // ------------------------- Буст -------------------------

    public const int BoostDurationMs = 3000;

    public const int BoostChargeMax = 3;

    public const int BoostMultiplier = 2;

    public int BoostCharge { get; private set; }

    public int BoostActivations { get; private set; }

    private long _boostEndMs = long.MinValue;

    private long _lastPositionMs;

    public bool BoostActive => _lastPositionMs < _boostEndMs;

    public long BoostRemainingMs => Math.Max(0, _boostEndMs - _lastPositionMs);

    public bool BoostReady => !BoostActive && BoostCharge >= BoostChargeMax;

    public bool TryActivateBoost()
    {
        if (IsFinished || !BoostReady)
            return false;
        BoostCharge = 0;
        BoostActivations++;
        _boostEndMs = _lastPositionMs + BoostDurationMs;
        return true;
    }

    public bool IsFinished { get; private set; }

    public double Accuracy
    {
        get
        {
            int total = CountPerfect + CountGreat + CountGood + CountMiss;
            if (total == 0) return 100.0;
            double weighted = CountPerfect * 100.0 + CountGreat * 66.6 + CountGood * 33.3;
            return weighted / total;
        }
    }

    public event Action<RuntimeNote, HitResult>? NoteJudged;

    public GameEngine(Beatmap map, int laneCount = 4)
    {
        LaneCount = laneCount;
        _laneHeld = new bool[laneCount];
        _activeHold = new RuntimeNote?[laneCount];
        _notes = map.Notes
            .Select(n => new RuntimeNote { Data = n.Clone() })
            .OrderBy(n => n.Data.TimeMs)
            .ToList();

        // Каждая восьмая нота (начиная с пятой) — буст-нота
        for (int i = 4; i < _notes.Count; i += 8)
            _notes[i].IsBoostNote = true;
    }

    public void Update(long positionMs, long songDurationMs)
    {
        if (IsFinished)
            return;

        _lastPositionMs = positionMs;

        foreach (var note in _notes)
        {
            if (note.State == NoteState.Waiting && positionMs - note.Data.TimeMs > Judge.GoodWindowMs)
            {
                note.State = NoteState.Missed;
                ApplyJudgment(note, HitResult.Miss);
            }
            else if (note.State == NoteState.Holding &&
                     positionMs - note.Data.EndTimeMs > Judge.GoodWindowMs)
            {
                // Конец удержания не дотянут (клавиша отпущена раньше, но движок ещё держит состояние)
                CompleteHold(note, note.StartJudgment);
            }
        }

        // Конец игры: все ноты обработаны и мелодия закончилась
        bool allDone = _notes.All(n => n.State is NoteState.Completed or NoteState.Missed);
        if (allDone && (positionMs > songDurationMs - 200 || positionMs > LastNoteEndMs() + 2000))
        {
            IsFinished = true;
        }
    }

    private long LastNoteEndMs() => _notes.Count == 0 ? 0 : _notes[^1].Data.EndTimeMs;

    public void KeyDown(int lane, long positionMs)
    {
        if (IsFinished || lane < 0 || lane >= LaneCount || _laneHeld[lane])
            return;
        _laneHeld[lane] = true;
        _lastPositionMs = positionMs;

        // Ищем ближайшую ожидающую ноту в этой дорожке в пределах окна «Хорошо»
        RuntimeNote? best = null;
        long bestDelta = long.MaxValue;
        foreach (var note in _notes)
        {
            if (note.State != NoteState.Waiting || note.Data.Lane != lane)
                continue;
            long delta = positionMs - note.Data.TimeMs;
            if (delta < -Judge.GoodWindowMs)
                break; // дальше только ещё более поздние ноты
            if (delta > Judge.GoodWindowMs)
                continue; // старая нота, которую движок ещё не успел снять
            if (Math.Abs(delta) < Math.Abs(bestDelta))
            {
                best = note;
                bestDelta = delta;
            }
        }

        if (best == null)
            return; // пустое нажатие — не штрафуем

        var judgment = Judge.Evaluate(bestDelta);
        if (best.Data.IsHold)
        {
            best.State = NoteState.Holding;
            best.StartJudgment = judgment;
            _activeHold[lane] = best;
        }
        else
        {
            best.State = NoteState.Completed;
            ApplyJudgment(best, judgment);
        }
    }

    public void KeyUp(int lane, long positionMs)
    {
        if (lane < 0 || lane >= LaneCount)
            return;
        _laneHeld[lane] = false;
        _lastPositionMs = positionMs;

        var hold = _activeHold[lane];
        if (hold == null)
            return;
        _activeHold[lane] = null;

        long remaining = hold.Data.EndTimeMs - positionMs;
        if (remaining <= Judge.GoodWindowMs)
        {
            // Клавиша отпущена у конца — удержание засчитано
            CompleteHold(hold, hold.StartJudgment);
        }
        else
        {
            // Отпущено заметно раньше конца — промах
            hold.State = NoteState.Missed;
            ApplyJudgment(hold, HitResult.Miss);
        }
    }

    private void CompleteHold(RuntimeNote note, HitResult judgment)
    {
        if (note.State != NoteState.Holding)
            return;
        note.State = NoteState.Completed;
        ApplyJudgment(note, judgment);
    }

    private void ApplyJudgment(RuntimeNote note, HitResult result)
    {
        switch (result)
        {
            case HitResult.Perfect: CountPerfect++; break;
            case HitResult.Great: CountGreat++; break;
            case HitResult.Good: CountGood++; break;
            case HitResult.Miss: CountMiss++; break;
        }

        if (result == HitResult.Miss)
        {
            Combo = 0;
        }
        else
        {
            Combo++;
            MaxCombo = Math.Max(MaxCombo, Combo);
        }

        Score += (Judge.ScoreFor(result) + Combo) * (BoostActive ? BoostMultiplier : 1);

        // Попадание по буст-ноте заряжает буст (активация — отдельной кнопкой)
        if (result != HitResult.Miss && note.IsBoostNote && BoostCharge < BoostChargeMax)
            BoostCharge++;

        NoteJudged?.Invoke(note, result);
    }

    public void ReleaseAllKeys()
    {
        for (int i = 0; i < LaneCount; i++)
        {
            _laneHeld[i] = false;
            if (_activeHold[i] != null)
            {
                // При паузе удержание не наказываем — просто снимаем
                _activeHold[i] = null;
            }
        }
    }
}

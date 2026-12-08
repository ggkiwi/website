using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class MonsterNodeCs : TextureButton
{
    private AnimationPlayer _animationPlayerMovement;
    private TweenLabelNumberCs _labelNumber;
    private Sprite2D _sprite2D;
    private HitMarkerCs _hitMarker;

    private float _fadeIndex;
    public float FadeIndex
    {
        get => _fadeIndex;
        set
        {
            _fadeIndex = value;
            _sprite2D.SetInstanceShaderParameter("fade_amount", _fadeIndex);
        }
    }

    private float _meltIndex;
    public float MeltIndex
    {
        get => _meltIndex;
        set
        {
            _meltIndex = value;
            _sprite2D.SetInstanceShaderParameter("progress", _meltIndex);
        }
    }

    private bool _skipIdle = false;

    private Vector2I _facingDirection;
    public Vector2I FacingDirection
    {
        get => _facingDirection;
        set
        {
            _facingDirection = value;
            if (_skipIdle) { return; }

            switch (_facingDirection)
            {
                case Vector2I(-1, -1):
                    _animationPlayerMovement.Play("idle_up_left");
                    break;
                case Vector2I(0, -1):
                    _animationPlayerMovement.Play("idle_up");
                    break;
                case Vector2I(1, -1):
                    _animationPlayerMovement.Play("idle_up_right");
                    break;
                case Vector2I(-1, 0):
                    _animationPlayerMovement.Play("idle_left");
                    break;
                case Vector2I(1, 0):
                    _animationPlayerMovement.Play("idle_right");
                    break;
                case Vector2I(-1, 1):
                    _animationPlayerMovement.Play("idle_down_left");
                    break;
                case Vector2I(0, 1):
                    _animationPlayerMovement.Play("idle_down");
                    break;
                case Vector2I(1, 1):
                    _animationPlayerMovement.Play("idle_down_right");
                    break;
            }
        }
    }

    private int _gridHeight = -6;
    private Vector2I _gridPosition;
    public Vector2I GridPosition
    {
        get => _gridPosition;
        set
        {
            _gridPosition = value;
            Position = new Vector2(64 * _gridPosition.X, _gridHeight + 64 * _gridPosition.Y);
        }
    }

    private MonsterCs _monster;
    public MonsterCs Monster
    {
        get => _monster;
        set
        {
            _monster = value;
            Initialize().TryAndCatch();
        }
    }

    private bool _hpInit = false;

    private int _hp;
    public int Hp
    {
        get => _hp;
        set
        {
            if (!_hpInit)
            {
                _hpInit = true;
                _hp = value;
                return;
            }

            int current = _hp;
            SetMonsterNumber(current - value, 0);
            PlayDamageAnim().TryAndCatch();
            ShowHitMarker();

            if (value < 0) { value = 0; }
            _hp = value;
            if (_hp == 0) { Death().TryAndCatch(); }
        }
    }

    private int _att;
    private int _def;
    private int _mag;
    private int _mDef;
    private int _crit;

    private int _rewardGold = 0;
    private int _rewardXp = 0;
    private ItemCs _rewardItem = null;

    public override void _Ready()
    {
        _animationPlayerMovement = GetNode<AnimationPlayer>("AnimationPlayerMovement");
        _labelNumber = GetNode<TweenLabelNumberCs>("LabelNumber");
        _sprite2D = GetNode<Sprite2D>("Sprite2D");
        _hitMarker = GetNode<HitMarkerCs>("HitMarkerCs");

        ZIndex = 2;
    }

    public async Task Initialize()
    {
        // Set shader Params
        FadeIndex = 0f;
        MeltIndex = 1f;
        SpawnVisuals();

        SetStats();
        _sprite2D.Texture = Monster.Texture;

        // Spice up initial load in animation
        int randWait = HelpCs.Instance.Rng.RandiRange(0, 5);
        await ToSignal(GetTree().CreateTimer(randWait), SceneTreeTimer.SignalName.Timeout);
        
        FacingDirection = new Vector2I(0, 1);
        SpecRewards();
    }

    public void SetStats()
    {
        Hp = Monster.Stats.Hp;
        _att = Monster.Stats.Att;
        _def = Monster.Stats.Def;
        _mag = Monster.Stats.Mag;
        _mDef = Monster.Stats.MDef;
        _crit = Monster.Stats.Crit;
    }

    public void SpawnVisuals()
    {
        Tween tween = CreateTween().SetProcessMode(Tween.TweenProcessMode.Physics).SetParallel();
        tween.TweenProperty(this, "FadeIndex", 1.0, 0);
        tween.TweenProperty(this, "MeltIndex", 0.0, 0);
    }

    public async Task PlayDamageAnim()
    {
        Vector2I oppVect = -1 * DataCs.Instance.PR.FacingDirection;
        _animationPlayerMovement.Play(HelpCs.Instance.DamageDirectionDict[oppVect]);

        await ToSignal(_animationPlayerMovement, AnimationPlayer.SignalName.AnimationFinished);
        FacingDirection = oppVect;
    }

    public void SetMonsterNumber(int amount, int type)
    {
        TweenLabelNumberCs newLabel = (TweenLabelNumberCs)_labelNumber.Duplicate();
        AddChild(newLabel);
        newLabel.Show();
        
        newLabel.Text = $"{amount}";
        newLabel.ChangeColor(type);
        newLabel.UpwardsTween().TryAndCatch();
    }

    public void ShowHitMarker()
    {
        HitMarkerCs newHitmark = (HitMarkerCs)_hitMarker.Duplicate();

        AddChild(newHitmark);
        newHitmark.Initialize().TryAndCatch();
    }

    public async Task Death()
    {
        RequestRewards();

        RemoveFromGroup("monsters");
        DataCs.Instance.EmitSignal(DataCs.SignalName.MonsterDied);

        await FadeOuTw(this, 0.5, 0.5);
        QueueFree();
    }

    public async Task FadeOuTw(Control input, double duration, double waitTime)
    {
        if (waitTime != 0) { await ToSignal(GetTree().CreateTimer(waitTime), SceneTreeTimer.SignalName.Timeout); }

        Vector2 currentPos = _sprite2D.Position;
        Tween tween = CreateTween().SetProcessMode(Tween.TweenProcessMode.Physics).SetParallel();
        tween.TweenProperty(this, "FadeIndex", 0, duration);
        tween.TweenProperty(this, "MeltIndex", 0.25, duration);
        tween.TweenProperty(_sprite2D, "position", currentPos + new Vector2(0, -70), duration);

        await ToSignal(tween, Tween.SignalName.Finished);
        input.Hide();
    }

    public void SpecRewards()
    {
        // Gold Gain - 60% nothing
        long goldChance = HelpCs.Instance.RandWeight([6, 4]);
        if (goldChance == 1) { _rewardGold = HelpCs.Instance.Rng.RandiRange(Monster.Gold.X, Monster.Gold.Y); }

        // Exp Gain - 40% nothing
        long xpChance = HelpCs.Instance.RandWeight([4, 6]);
        if (xpChance == 1) { _rewardXp = HelpCs.Instance.Rng.RandiRange(Monster.Xp.X, Monster.Xp.Y); }

        // Item Drop - 80% nothing
        long itemChance = HelpCs.Instance.RandWeight([2, 8]);
        long itemIndex;
        if (itemChance == 1) 
        {
            itemIndex = HelpCs.Instance.RandWeight(Monster.Loot.Values.ToArray()); // implementation?
            _rewardItem = Monster.Loot.Keys.ToArray()[itemIndex]; // dictionary implementation?
        }

        // Job Xp gain - 100% (no drops though)
    }

    public void RequestRewards()
    {
        if (_rewardItem != null) { DataCs.Instance.EmitSignal(DataCs.SignalName.SpawnDungeonItem, GridPosition, _rewardItem); }
        if (_rewardGold != 0) { DataCs.Instance.EmitSignal(DataCs.SignalName.SpawnDungeonGold, GridPosition, _rewardGold); }
        if (_rewardXp != 0) { DataCs.Instance.EmitSignal(DataCs.SignalName.SpawnDungeonXp, GridPosition, _rewardXp); }

        DataCs.Instance.PR.EmitSignal(PRes.SignalName.RewardsSpawned);
    }

}

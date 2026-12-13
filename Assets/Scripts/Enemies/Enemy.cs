using UnityEngine;

/// <summary>Runtime state and animation driver for one Skeleton enemy instance.</summary>
public class Enemy : MonoBehaviour
{
    private enum FinalBossState { None, Phase1, Phase1Death, Transforming, Phase2, FinalDeath, Victory }
    private enum FlyingDeathPhase { None, FlyToFall, Falling, Death }
    private const float BatFallSpeed = 2f;
    private static readonly int BatFlyToFallState = Animator.StringToHash("Bat_FlyToFall");
    private static readonly int BatFallState = Animator.StringToHash("Bat_Fall");
    private static readonly int FlyingEyeFallState = Animator.StringToHash("FlyingEye_Fall");
    private static readonly int CrowFallState = Animator.StringToHash("Crow_Fall");
    private static readonly int DamageFlashAmountId = Shader.PropertyToID("_DamageFlashAmount");
    private int IdleState;
    private int WalkState;
    private int TakeHitState;
    private int DeathState;
    private int AttackState;

    private EnemyConfig config;
    private TriunviratoGame game;
    private Animator animator;
    private SpriteRenderer actorRenderer;
    private WorldHealthBar healthBar;
    private bool isBoss;
    private bool isDead;
    private bool hasReachedCastle;
    private bool rewardGranted;
    private float currentHealth;
    private float movementSpeed;
    private float attackAnimationSpeed = 1f;
    [SerializeField, Min(0f), Tooltip("Duración del destello blanco tras un impacto, en segundos. Cinco frames a 60 FPS son aproximadamente 0,083 s.")]
    private float damageFlashDuration = 5f / 60f;
    private float normalAnimationSpeed = 1f;
    private float damageSlowRemaining;
    private float damageFlashRemaining;
    private MaterialPropertyBlock actorPropertyBlock;
    private float castleAttackImpactDelay;
    private float castleAttackTimer;
    private float allyAttackTimer;
    private float idleRemaining;
    private float deathFallbackTimer;
    private float flyingDeathPhaseTimer;
    private FlyingDeathPhase flyingDeathPhase;
    private float rootedUntil;
    private float knockbackTargetX;
    private float knockbackSpeed;
    private bool isBeingKnockedBack;
    private bool isRooted;
    private TimedCombatEffects combatEffects;
    private Transform center;
    private FinalBossState finalBossState;
    private int finalBossWalkHash, finalBossTransformHash, finalBossFlyHash, finalBossDieHash;
    private float bossStateTimer, bossTransformDuration, bossCastleAttackTimer;
    private bool bossVictoryReported;
    private bool bossAtCastle;

    public bool IsDead => isDead || finalBossState == FinalBossState.Phase1Death || finalBossState == FinalBossState.Transforming || finalBossState == FinalBossState.FinalDeath || finalBossState == FinalBossState.Victory;
    public bool IsBoss => isBoss;
    public bool IsFlying => config != null && (config.Id == "enemy-bat" || config.Id == "enemy-flying-eye" || config.Id == "enemy-crow");
    public bool IsFinalBoss => config != null && config.IsFinalBoss;
    public bool RewardGranted => rewardGranted;
    public float CurrentHealth => currentHealth;
    public float MaximumHealth { get; private set; }
    public float ExperienceReward => config != null ? config.ExperienceReward : 0f;
    public TimedCombatEffects Effects => combatEffects;
    public Vector3 AimPosition => center != null ? center.position : transform.position;
    public bool IsRooted => isRooted || Time.time < rootedUntil;

    internal void HideHealthBar() => healthBar?.SetVisible(false);

    private void LateUpdate()
    {
        if (animator == null || isDead) return;
        if (config != null && config.IsFinalBoss &&
            (finalBossState == FinalBossState.Phase1Death || (bossAtCastle &&
             (finalBossState == FinalBossState.Phase1 || finalBossState == FinalBossState.Phase2))))
        {
            animator.speed = 0f;
            return;
        }
        animator.speed = IsRooted ? 0f : GetEffectiveAnimationSpeed();
    }

    internal void Initialize(EnemyConfig enemyConfig, TriunviratoGame owner, int wave, bool boss, RuntimeAnimatorController animatorControllerOverride = null)
    {
        config = enemyConfig;
        game = owner;
        isBoss = boss;
        finalBossState = config.IsFinalBoss ? FinalBossState.Phase1 : FinalBossState.None;
        finalBossWalkHash = Animator.StringToHash(config.FinalBossWalkState);
        finalBossTransformHash = Animator.StringToHash(config.FinalBossTransformState);
        finalBossFlyHash = Animator.StringToHash(config.FinalBossFlyState);
        finalBossDieHash = Animator.StringToHash(config.FinalBossDieState);
        center = null;
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (child != transform && child.name == "Centro")
            {
                center = child;
                break;
            }
        }
        IdleState = Animator.StringToHash(config.IdleAnimationState);
        WalkState = Animator.StringToHash(config.WalkAnimationState);
        TakeHitState = Animator.StringToHash(config.TakeHitAnimationState);
        DeathState = Animator.StringToHash(config.DeathAnimationState);
        AttackState = Animator.StringToHash(config.AttackAnimationState);
        animator = GetComponent<Animator>();
        if (animatorControllerOverride != null) animator.runtimeAnimatorController = animatorControllerOverride;
        actorRenderer = GetComponentInChildren<SpriteRenderer>();
        actorPropertyBlock = new MaterialPropertyBlock();
        SetDamageFlash(false);
        combatEffects = GetComponent<TimedCombatEffects>();
        if (combatEffects == null) combatEffects = gameObject.AddComponent<TimedCombatEffects>();
        currentHealth = MaximumHealth = config.GetMaximumHealth(wave);
        movementSpeed = config.GetMovementSpeed(wave);
        damageSlowRemaining = 0f;
        healthBar = GetComponent<WorldHealthBar>();
        if (healthBar == null) healthBar = gameObject.AddComponent<WorldHealthBar>();
        healthBar.Initialize(actorRenderer, config.HealthBarLength, config.HealthBarHeight,
            config.HealthBarOffset, center);
        healthBar.SetHealth(currentHealth, MaximumHealth);

        float attackClipLength = GetClipLength(AttackState, config.AttackAnimationState, 1f);
        attackAnimationSpeed = attackClipLength / Mathf.Max(0.1f, config.CastleAttackInterval);
        castleAttackImpactDelay = GetCastleAttackImpactDelay();
        allyAttackTimer = config.CastleAttackInterval;
        idleRemaining = config.InitialIdleDuration;
        deathFallbackTimer = config.DeathAnimationFallbackSeconds;
        if (config.IsFinalBoss) PlayFinalBossState(finalBossWalkHash);
        else PlayState(IdleState, 1f);
    }

    /// <summary>Returns only the damage that actually reduced health, capped by remaining health.</summary>
    internal float ApplyDamage(float amount)
    {
        if (IsDead || amount <= 0f)
            return 0f;

        float appliedDamage = Mathf.Min(currentHealth, amount * (combatEffects != null ? combatEffects.IncomingDamageMultiplier : 1f));
        currentHealth = Mathf.Max(0f, currentHealth - appliedDamage);
        healthBar?.SetHealth(currentHealth, MaximumHealth);
        if (currentHealth <= 0f)
        {
            if (config.IsFinalBoss)
            {
                currentHealth = 0f;
                finalBossState = finalBossState == FinalBossState.Phase1 ? FinalBossState.Phase1Death : FinalBossState.FinalDeath;
                bossStateTimer = finalBossState == FinalBossState.Phase1Death ? 1f : 2f;
                healthBar?.SetHealth(0f, MaximumHealth);
                ClearDamageFeedback();
                isBeingKnockedBack = false;
                combatEffects?.ClearAll();
                if (finalBossState == FinalBossState.FinalDeath) PlayFinalBossState(finalBossDieHash);
                return appliedDamage;
            }
            isDead = true;
            ClearDamageFeedback();
            RefreshDamageFlash();
            isBeingKnockedBack = false;
            isRooted = false;
            rootedUntil = 0f;
            combatEffects?.ClearAll();
            healthBar?.SetVisible(false);
            if (IsFlying)
                BeginFlyingDeath();
            else
            {
                PlayState(DeathState, 1f);
                deathFallbackTimer = config.DeathAnimationFallbackSeconds;
            }
            GameSoundManager.Instance?.PlayEnemyDeath(config.DeathSound);
            return appliedDamage;
        }

        RefreshDamageFeedback();
        return appliedDamage;
    }

    internal void ApplyRooted(float duration)
    {
        if (IsDead || duration <= 0f)
            return;
        rootedUntil = Mathf.Max(rootedUntil, Time.time + duration);
    }

    /// <summary>Moves an enemy by a bounded horizontal impulse unless zombie grasp currently owns its movement.</summary>
    internal bool TryApplyKnockback(float signedDistance, float speed, float minimumX, float maximumX)
    {
        if (IsDead || IsRooted || Mathf.Abs(signedDistance) <= 0.001f || speed <= 0f) return false;
        knockbackTargetX = Mathf.Clamp(transform.position.x + signedDistance, minimumX, maximumX);
        if (Mathf.Abs(knockbackTargetX - transform.position.x) <= 0.001f) return false;
        knockbackSpeed = speed;
        isBeingKnockedBack = true;
        return true;
    }

    /// <summary>Moves toward the castle and returns true after the death animation has finished.</summary>
    internal bool Tick(float deltaTime, Vector3 castlePosition, KnightAlly knightTarget = null)
    {
        if (config != null && config.IsFinalBoss)
            return TickFinalBoss(deltaTime, castlePosition);
        TickDamageFeedback(deltaTime);
        if (isDead)
        {
            if (flyingDeathPhase != FlyingDeathPhase.None)
                return TickFlyingDeath(deltaTime);

            deathFallbackTimer -= deltaTime;
            int resolvedDeathState = ResolveStateHash(DeathState);
            if (animator == null || !animator.HasState(0, resolvedDeathState))
                return deathFallbackTimer <= 0f;

            AnimatorStateInfo deathInfo = animator.GetCurrentAnimatorStateInfo(0);
            return (deathInfo.shortNameHash == resolvedDeathState && deathInfo.normalizedTime >= 1f) ||
                   deathFallbackTimer <= 0f;
        }

        if (Time.time < rootedUntil)
        {
            if (!isRooted)
            {
                isRooted = true;
                if (animator != null)
                    animator.speed = 0f;
            }
            return false;
        }
        if (isRooted)
        {
            isRooted = false;
            if (animator != null)
                animator.speed = GetEffectiveAnimationSpeed();
        }

        if (isBeingKnockedBack)
        {
            float nextX = Mathf.MoveTowards(transform.position.x, knockbackTargetX, knockbackSpeed * deltaTime);
            transform.position = new Vector3(nextX, transform.position.y, transform.position.z);
            PlayState(IdleState, 1f);
            if (Mathf.Abs(nextX - knockbackTargetX) <= 0.001f) isBeingKnockedBack = false;
            return false;
        }

        if (knightTarget != null && !knightTarget.IsDead &&
            Vector2.Distance(transform.position, knightTarget.transform.position) <= knightTarget.EnemyEngagementRange)
        {
            hasReachedCastle = false;
            allyAttackTimer -= deltaTime;
            if (allyAttackTimer <= 0f)
            {
                allyAttackTimer = config.CastleAttackInterval;
                PlayState(AttackState, attackAnimationSpeed);
                knightTarget.ApplyDamage(config.GetCastleDamage());
            }
            else if (animator != null && animator.GetCurrentAnimatorStateInfo(0).shortNameHash != AttackState)
                PlayState(AttackState, attackAnimationSpeed);
            return false;
        }
        allyAttackTimer = config.CastleAttackInterval;

        // Castle damage is driven by a timer as well as the animation event. The timer
        // keeps attacks working if Take Hit (or another state) interrupts the Attack clip.
        if (hasReachedCastle)
        {
            castleAttackTimer -= deltaTime;
            if (castleAttackTimer <= 0f)
                ApplyCastleAttackDamage();
        }

        if (idleRemaining > 0f)
        {
            idleRemaining -= deltaTime;
            return false;
        }

        if (hasReachedCastle)
        {
            if (animator != null && animator.GetCurrentAnimatorStateInfo(0).shortNameHash != AttackState)
                PlayState(AttackState, attackAnimationSpeed);
            return false;
        }

        float effectiveMovementSpeed = movementSpeed * (combatEffects != null ? combatEffects.MovementSpeedMultiplier : 1f) * GetDamageSlowMultiplier();
        transform.position = Vector3.MoveTowards(transform.position, castlePosition, effectiveMovementSpeed * deltaTime);
        if (Vector2.Distance(transform.position, castlePosition) <= 0.2f)
        {
            hasReachedCastle = true;
            castleAttackTimer = castleAttackImpactDelay;
            PlayState(AttackState, attackAnimationSpeed);
        }
        else if (animator != null && animator.GetCurrentAnimatorStateInfo(0).shortNameHash != WalkState)
        {
            PlayState(WalkState, 1f);
        }

        return false;
    }

    private void BeginFlyingDeath()
    {
        deathFallbackTimer = config.DeathAnimationFallbackSeconds;
        if (config.Id == "enemy-bat")
        {
            flyingDeathPhase = FlyingDeathPhase.FlyToFall;
            flyingDeathPhaseTimer = GetClipLength(BatFlyToFallState, "Bat_FlyToFall", 0.5f);
            PlayState(BatFlyToFallState, 1f);
        }
        else
        {
            flyingDeathPhase = FlyingDeathPhase.Falling;
            PlayState(config.Id == "enemy-crow" ? CrowFallState : FlyingEyeFallState, 1f);
        }
    }

    private bool TickFlyingDeath(float deltaTime)
    {
        if (flyingDeathPhase == FlyingDeathPhase.FlyToFall)
        {
            flyingDeathPhaseTimer -= deltaTime;
            if (flyingDeathPhaseTimer <= 0f)
            {
                flyingDeathPhase = FlyingDeathPhase.Falling;
                PlayState(BatFallState, 1f);
            }
            return false;
        }

        if (flyingDeathPhase == FlyingDeathPhase.Falling)
        {
            float nextY = Mathf.MoveTowards(transform.position.y, 0f, BatFallSpeed * deltaTime);
            transform.position = new Vector3(transform.position.x, nextY, transform.position.z);
            if (nextY <= 0f)
            {
                transform.position = new Vector3(transform.position.x, 0f, transform.position.z);
                flyingDeathPhase = FlyingDeathPhase.Death;
                deathFallbackTimer = config.DeathAnimationFallbackSeconds;
                PlayState(DeathState, 1f);
            }
            return false;
        }

        deathFallbackTimer -= deltaTime;
        if (animator == null || !animator.HasState(0, DeathState))
            return deathFallbackTimer <= 0f;
        AnimatorStateInfo deathInfo = animator.GetCurrentAnimatorStateInfo(0);
        return (deathInfo.shortNameHash == DeathState && deathInfo.normalizedTime >= 1f) ||
               deathFallbackTimer <= 0f;
    }

    private bool TickFinalBoss(float deltaTime, Vector3 castlePosition)
    {
        TickDamageFeedback(deltaTime);
        if (finalBossState == FinalBossState.Phase1Death)
        {
            bossStateTimer -= deltaTime;
            if (bossStateTimer <= 0f)
            {
                finalBossState = FinalBossState.Transforming;
                bossTransformDuration = Mathf.Max(0.1f, GetClipLength(finalBossTransformHash, config.FinalBossTransformState, 1f));
                bossStateTimer = bossTransformDuration;
                healthBar?.SetVisible(true);
                PlayFinalBossState(finalBossTransformHash);
            }
            return false;
        }
        if (finalBossState == FinalBossState.Transforming)
        {
            bossStateTimer -= deltaTime;
            currentHealth = MaximumHealth * (1f - Mathf.Clamp01(bossStateTimer / bossTransformDuration));
            healthBar?.SetHealth(currentHealth, MaximumHealth);
            if (bossStateTimer <= 0f)
            {
                currentHealth = MaximumHealth;
                healthBar?.SetHealth(currentHealth, MaximumHealth);
                finalBossState = FinalBossState.Phase2;
                bossCastleAttackTimer = 0f;
                PlayFinalBossState(finalBossFlyHash);
            }
            return false;
        }
        if (finalBossState == FinalBossState.FinalDeath)
        {
            bossStateTimer -= deltaTime;
            if (bossStateTimer <= 0f && !bossVictoryReported)
            {
                bossVictoryReported = true;
                finalBossState = FinalBossState.Victory;
                game?.FinalBossVictory();
                gameObject.SetActive(false);
            }
            return false;
        }
        if (finalBossState != FinalBossState.Phase1 && finalBossState != FinalBossState.Phase2) return false;
        if (Time.time < rootedUntil)
        {
            if (animator != null) animator.speed = 0f;
            return false;
        }
        if (isBeingKnockedBack)
        {
            float nextX = Mathf.MoveTowards(transform.position.x, knockbackTargetX, knockbackSpeed * deltaTime);
            transform.position = new Vector3(nextX, transform.position.y, transform.position.z);
            if (Mathf.Abs(nextX - knockbackTargetX) <= 0.001f) isBeingKnockedBack = false;
            return false;
        }
        if (Vector2.Distance(transform.position, castlePosition) <= 0.2f)
        {
            if (!bossAtCastle) bossCastleAttackTimer = config.CastleAttackInterval;
            bossAtCastle = true;
            bossCastleAttackTimer -= deltaTime;
            if (animator != null) animator.speed = 0f;
            if (bossCastleAttackTimer <= 0f)
            {
                game?.ApplyCastleDamage(config.GetCastleDamage());
                bossCastleAttackTimer = config.CastleAttackInterval;
            }
            return false;
        }
        bossAtCastle = false;
        if (animator != null) animator.speed = GetEffectiveAnimationSpeed();
        float effectiveSpeed = movementSpeed * (combatEffects != null ? combatEffects.MovementSpeedMultiplier : 1f) * GetDamageSlowMultiplier();
        transform.position = Vector3.MoveTowards(transform.position, castlePosition, effectiveSpeed * deltaTime);
        int movingState = finalBossState == FinalBossState.Phase1 ? finalBossWalkHash : finalBossFlyHash;
        if (animator != null && animator.GetCurrentAnimatorStateInfo(0).shortNameHash != movingState) PlayFinalBossState(movingState);
        return false;
    }

    private void PlayFinalBossState(int stateHash)
    {
        if (animator == null || !animator.HasState(0, stateHash)) return;
        animator.Play(stateHash, 0, 0f);
        animator.speed = 1f;
    }

    /// <summary>Animation Event on the weapon impact frame; timer is a fallback if the clip is interrupted.</summary>
    public void OnCastleAttackImpact()
    {
        if (!isDead && hasReachedCastle && game != null &&
            castleAttackTimer <= Mathf.Max(0.02f, Time.deltaTime * 1.5f))
            ApplyCastleAttackDamage();
    }

    internal void MarkRewardGranted() => rewardGranted = true;

    private void PlayState(int stateHash, float speed)
    {
        if (animator == null)
            return;

        int selectedState = ResolveStateHash(stateHash);
        if (!animator.HasState(0, selectedState)) return;

        if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash != selectedState)
            animator.Play(selectedState, 0, 0f);
        normalAnimationSpeed = speed;
        animator.speed = isRooted ? 0f : GetEffectiveAnimationSpeed();
    }

    private float GetEffectiveAnimationSpeed() => normalAnimationSpeed * GetDamageSlowMultiplier();

    private float GetDamageSlowMultiplier() => damageSlowRemaining > 0f && config != null
        ? 1f - config.SlowPercentage / 100f
        : 1f;

    private void RefreshDamageFeedback()
    {
        damageSlowRemaining = Mathf.Max(damageSlowRemaining, config != null ? config.SlowDuration : 0f);
        if (animator != null)
            animator.speed = isRooted ? 0f : GetEffectiveAnimationSpeed();
        RefreshDamageFlash();
    }

    private void RefreshDamageFlash()
    {
        if (actorRenderer == null || damageFlashDuration <= 0f) return;
        damageFlashRemaining = Mathf.Max(damageFlashRemaining, damageFlashDuration);
        SetDamageFlash(true);
    }

    private void TickDamageFeedback(float deltaTime)
    {
        if (damageSlowRemaining > 0f)
        {
            damageSlowRemaining = Mathf.Max(0f, damageSlowRemaining - deltaTime);
            if (damageSlowRemaining <= 0f && animator != null)
                animator.speed = isRooted ? 0f : normalAnimationSpeed;
        }
        if (damageFlashRemaining > 0f)
        {
            damageFlashRemaining = Mathf.Max(0f, damageFlashRemaining - deltaTime);
            if (damageFlashRemaining <= 0f)
                SetDamageFlash(false);
        }
    }

    private void ClearDamageFeedback()
    {
        damageSlowRemaining = 0f;
        damageFlashRemaining = 0f;
        SetDamageFlash(false);
    }

    private void SetDamageFlash(bool enabled)
    {
        if (actorRenderer == null) return;
        if (actorPropertyBlock == null) actorPropertyBlock = new MaterialPropertyBlock();
        actorRenderer.GetPropertyBlock(actorPropertyBlock);
        actorPropertyBlock.SetFloat(DamageFlashAmountId, enabled ? 1f : 0f);
        actorRenderer.SetPropertyBlock(actorPropertyBlock);
    }

    private int ResolveStateHash(int stateHash)
    {
        if (animator == null || animator.HasState(0, stateHash))
            return stateHash;

        string alias = stateHash == IdleState ? "BringerOfDeath_Idle" :
            stateHash == WalkState ? "BringerOfDeath_Walk" :
            stateHash == TakeHitState ? "BringerOfDeath_Hurt" :
            stateHash == DeathState ? "BringerOfDeath_Death" : null;
        return string.IsNullOrEmpty(alias) ? stateHash : Animator.StringToHash(alias);
    }

    private float GetClipLength(int stateHash, string stateName, float fallback)
    {
        if (animator == null || animator.runtimeAnimatorController == null)
            return fallback;

        foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
        {
            if (Animator.StringToHash(clip.name) == stateHash || clip.name == stateName || clip.name == GetBossClipName(stateHash))
                return clip.length;
        }
        return fallback;
    }

    private string GetBossClipName(int stateHash)
    {
        if (stateHash == IdleState) return "BringerOfDeath_Idle";
        if (stateHash == WalkState) return "BringerOfDeath_Walk";
        if (stateHash == TakeHitState) return "BringerOfDeath_Hurt";
        if (stateHash == DeathState) return "BringerOfDeath_Death";
        if (stateHash == AttackState) return "BringerOfDeath_Attack";
        return null;
    }

    private float GetCastleAttackImpactDelay()
    {
        float interval = config.CastleAttackInterval;
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
            {
                if (Animator.StringToHash(clip.name) != AttackState && clip.name != config.AttackAnimationState && clip.name != GetBossClipName(AttackState) || clip.length <= 0f)
                    continue;

                foreach (AnimationEvent animationEvent in clip.events)
                {
                    if (animationEvent.functionName == nameof(OnCastleAttackImpact))
                        return Mathf.Clamp(animationEvent.time / clip.length, 0f, 1f) * interval;
                }
            }
        }

        return interval * 0.75f;
    }

    private void ApplyCastleAttackDamage()
    {
        if (isDead || !hasReachedCastle || game == null)
            return;

        game.ApplyCastleDamage(config.GetCastleDamage());
        castleAttackTimer = config.CastleAttackInterval;
    }
}

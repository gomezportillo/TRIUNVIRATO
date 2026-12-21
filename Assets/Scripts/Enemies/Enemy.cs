using System.Collections.Generic;
using UnityEngine;

/// <summary>Runtime state and animation driver for one Skeleton enemy instance.</summary>
public class Enemy : MonoBehaviour
{
    private enum FinalBossState { None, IntroWalk, IntroIdle, Phase1, PortalOpening, PortalOne, PortalTwo, Phase1Death, Transforming, Phase2, FinalDeathFalling, FinalDeath, Victory }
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
    private int finalBossWalkHash, finalBossFlyHash, finalBossDieHash;
    private float bossStateTimer, bossTransformDuration, phaseTransitionStartY, bossCastleAttackTimer, bossAttackElapsed;
    private bool bossPortalSpawned;
    private float initialBossY, finalDeathStartY;
    private bool bossVictoryReported;
    private bool bossAtCastle;
    private bool firstPortalUsed, secondPortalUsed;
    private GameObject bossPortal;
    private Vector3 bossPortalSpawnPosition;
    private readonly List<Enemy> portalMinions = new List<Enemy>();
    private int portalMinionsRemainingToSpawn;
    private float portalSpawnTimer;
    private bool pendingBringerPortal;
    [Header("Mushroom: apoyo de esporas")]
    [SerializeField] private GameObject poisonExplosionPrefab;
    [SerializeField] private GameObject unstoppableBuffIconPrefab;
    [SerializeField, Min(0.1f)] private float unstoppableBuffDuration = 3f;
    [SerializeField] private Sprite[] unstoppableBuffIconFrames = new Sprite[6];
    [SerializeField, Min(1f)] private float unstoppableBuffIconFrameRate = 12f;
    [SerializeField] private Vector2 mushroomDetonationXRange = new Vector2(-4f, 2f);
    private bool mushroomDetonationPending;
    private bool mushroomDetonated;
    private bool mushroomExplosionSpawned;
    private float mushroomDetonationX;
    private float mushroomAttackTimer;
    private float mushroomAttackDuration;
    private int mushroomAttackState;
    [SerializeField, Min(0f)] private float mushroomAttackImpactTime = 0.6f;
    private const string UnstoppableEffectId = "unstoppable";
    [SerializeField, Tooltip("Orden base del sprite de enemigos. Se ajusta según su coordenada Y.")] private int depthSortingOrderBase = 10;
    [SerializeField, Min(0f), Tooltip("Cuántos niveles de sortingOrder cambia por unidad de Y.")] private float depthSortingOrderPerUnit = 20f;
    [SerializeField, Min(0f), Tooltip("Altura visual que se resta a los voladores para ordenar su profundidad respecto al suelo.")] private float flyingDepthHeightOffset = 2f;
    [SerializeField, Min(0f), Tooltip("Ajuste de profundidad para Cthulu en la fase voladora; compensa su subida visual.")] private float finalBossFlyingDepthHeightOffset = 1f;

    public bool IsDead => isDead || finalBossState == FinalBossState.Phase1Death || finalBossState == FinalBossState.Transforming || finalBossState == FinalBossState.FinalDeathFalling || finalBossState == FinalBossState.FinalDeath || finalBossState == FinalBossState.Victory;
    public bool IsBoss => isBoss;
    public bool IsFlying => config != null && (config.Id == "enemy-bat" || config.Id == "enemy-flying-eye" || config.Id == "enemy-crow" ||
        (config.IsFinalBoss && finalBossState == FinalBossState.Phase2));
    public bool IsFinalBoss => config != null && config.IsFinalBoss;
    internal bool FinalBossIntroComplete => finalBossState != FinalBossState.IntroWalk && finalBossState != FinalBossState.IntroIdle;
    public bool RewardGranted => rewardGranted;
    public float CurrentHealth => currentHealth;
    public float MaximumHealth { get; private set; }
    public float ExperienceReward => config != null ? config.ExperienceReward : 0f;
    public TimedCombatEffects Effects => combatEffects;
    public Vector3 AimPosition => center != null ? center.position : transform.position;
    public bool IsRooted => isRooted || Time.time < rootedUntil;
    public bool IsUnstoppable => combatEffects != null && combatEffects.Has(UnstoppableEffectId);

    private static bool CrossesMushroomDetonationX(float fromX, float toX, float targetX) =>
        (fromX >= targetX && toX <= targetX) || (fromX <= targetX && toX >= targetX);

    private void SpawnPoisonExplosion()
    {
        mushroomExplosionSpawned = true;
        if (poisonExplosionPrefab == null) return;
        GameObject explosion = Instantiate(poisonExplosionPrefab, transform.position, Quaternion.identity);
        SpriteRenderer explosionRenderer = explosion.GetComponentInChildren<SpriteRenderer>(true);
        if (explosionRenderer != null)
        {
            if (actorRenderer != null) explosionRenderer.sortingLayerID = actorRenderer.sortingLayerID;
            explosionRenderer.sortingOrder = actorRenderer != null ? actorRenderer.sortingOrder + 10 : 20;
        }
        CircleCollider2D circle = explosion.GetComponent<CircleCollider2D>();
        Vector2 centerPoint = circle != null ? (Vector2)explosion.transform.TransformPoint(circle.offset) : (Vector2)explosion.transform.position;
        float radius = circle != null ? circle.radius * Mathf.Max(Mathf.Abs(explosion.transform.lossyScale.x), Mathf.Abs(explosion.transform.lossyScale.y)) : 1f;
        foreach (Enemy target in FindObjectsOfType<Enemy>())
        {
            if (target == null || target.IsDead || Vector2.Distance(centerPoint, target.transform.position) > radius) continue;
            if (target.combatEffects == null) target.combatEffects = target.GetComponent<TimedCombatEffects>() ?? target.gameObject.AddComponent<TimedCombatEffects>();
            target.combatEffects.Apply(new TimedCombatEffects.Snapshot
            {
                id = UnstoppableEffectId,
                owner = "Mushroom",
                remaining = unstoppableBuffDuration,
                damageMultiplier = 1f,
                attackSpeedMultiplier = 1f,
                movementSpeedMultiplier = 1f,
                incomingDamageMultiplier = 1f,
                iconPrefab = unstoppableBuffIconPrefab,
                animationIconFrames = unstoppableBuffIconFrames,
                iconFrameRate = unstoppableBuffIconFrameRate,
                iconFreezeNormalizedTime = 1f,
                iconSize = 1f,
                iconOffset = new Vector2(0.35f, 0.25f),
                iconVerticalSpacing = 0.35f
            });
            target.rootedUntil = Time.time;
            target.isRooted = false;
            target.isBeingKnockedBack = false;
        }
        float lifetime = 1.5f;
        Animator effectAnimator = explosion.GetComponent<Animator>();
        if (effectAnimator != null && effectAnimator.runtimeAnimatorController != null)
            foreach (AnimationClip clip in effectAnimator.runtimeAnimatorController.animationClips)
                lifetime = Mathf.Max(lifetime, clip.length);
        Destroy(explosion, lifetime);
    }

    internal void HideHealthBar() => healthBar?.SetVisible(false);

    private void LateUpdate()
    {
        if (animator == null || isDead) return;
        UpdateDepthSortingOrder();
        if (finalBossState == FinalBossState.Transforming)
        {
            animator.speed = 0f;
            return;
        }
        animator.speed = IsRooted ? 0f : GetEffectiveAnimationSpeed();
    }

    private void UpdateDepthSortingOrder()
    {
        if (actorRenderer == null) return;
        float flyingOffset = IsFlying ? (IsFinalBoss ? finalBossFlyingDepthHeightOffset : flyingDepthHeightOffset) : 0f;
        float depthY = transform.position.y - flyingOffset;
        actorRenderer.sortingOrder = depthSortingOrderBase - Mathf.RoundToInt(depthY * depthSortingOrderPerUnit);
    }

    internal void Initialize(EnemyConfig enemyConfig, TriunviratoGame owner, int wave, bool boss, RuntimeAnimatorController animatorControllerOverride = null)
    {
        config = enemyConfig;
        game = owner;
        isBoss = boss;
        initialBossY = transform.position.y;
        finalBossState = config.IsFinalBoss ? FinalBossState.IntroWalk : FinalBossState.None;
        finalBossWalkHash = Animator.StringToHash(config.FinalBossWalkState);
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
        if (config.IsFinalBoss && config.FinalBossEntranceSound != null)
            StartCoroutine(PlayFinalBossEntranceSound(config.FinalBossEntranceSound, config.FinalBossEntranceSoundDelay));
        if (config.Id == "enemy-mushroom")
        {
            mushroomDetonationPending = true;
            mushroomDetonated = mushroomExplosionSpawned = false;
            mushroomDetonationX = Random.Range(Mathf.Min(mushroomDetonationXRange.x, mushroomDetonationXRange.y), Mathf.Max(mushroomDetonationXRange.x, mushroomDetonationXRange.y));
            mushroomAttackState = Animator.StringToHash("Mushroom_Attack3");
        }
    }

    /// <summary>Returns only the damage that actually reduced health, capped by remaining health.</summary>
    internal float ApplyDamage(float amount)
    {
        if (IsDead || amount <= 0f)
            return 0f;

        if (config != null && config.IsFinalBoss && finalBossState != FinalBossState.Phase1 && finalBossState != FinalBossState.Phase2)
            return 0f;

        float appliedDamage = Mathf.Min(currentHealth, amount * (combatEffects != null ? combatEffects.IncomingDamageMultiplier : 1f));
        if (config != null && config.IsFinalBoss && finalBossState == FinalBossState.Phase1)
        {
            float threshold = !firstPortalUsed ? MaximumHealth * (2f / 3f) :
                !secondPortalUsed ? MaximumHealth / 3f : 0f;
            if (threshold > 0f && currentHealth > threshold)
                appliedDamage = Mathf.Min(appliedDamage, currentHealth - threshold);
        }
        currentHealth = Mathf.Max(0f, currentHealth - appliedDamage);
        healthBar?.SetHealth(currentHealth, MaximumHealth);
        if (config != null && config.IsFinalBoss && finalBossState == FinalBossState.Phase1)
        {
            if (!firstPortalUsed && currentHealth <= MaximumHealth * (2f / 3f))
            {
                firstPortalUsed = true;
                BeginFinalBossPortal(false);
                return appliedDamage;
            }
            if (firstPortalUsed && !secondPortalUsed && currentHealth <= MaximumHealth / 3f)
            {
                secondPortalUsed = true;
                BeginFinalBossPortal(true);
                return appliedDamage;
            }
        }
        if (currentHealth <= 0f)
        {
            if (config.IsFinalBoss)
            {
                BeginFinalBossDeath(finalBossState == FinalBossState.Phase1);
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

    internal bool DebugAdvanceFinalBossHealth()
    {
        if (!IsFinalBoss || (finalBossState != FinalBossState.Phase1 && finalBossState != FinalBossState.Phase2))
            return false;

        float targetHealth;
        if (finalBossState == FinalBossState.Phase1)
        {
            targetHealth = !firstPortalUsed ? MaximumHealth * (2f / 3f) :
                !secondPortalUsed ? MaximumHealth / 3f : 0f;
        }
        else
        {
            float third = MaximumHealth / 3f;
            targetHealth = currentHealth <= third + 0.01f ? 0f : currentHealth - third;
        }

        float debugDamage = Mathf.Max(0f, currentHealth - targetHealth);
        if (debugDamage <= 0f) return false;
        ApplyDamage(debugDamage);
        return true;
    }

    internal bool DebugCancelFirstPortal()
    {
        bool firstPortalActive = finalBossState == FinalBossState.PortalOne ||
            (finalBossState == FinalBossState.PortalOpening && !pendingBringerPortal);
        if (!IsFinalBoss || !firstPortalActive)
            return false;

        if (bossPortal != null) Destroy(bossPortal);
        bossPortal = null;
        portalMinionsRemainingToSpawn = 0;
        portalMinions.Clear();
        finalBossState = FinalBossState.Phase1;
        PlayFinalBossState(finalBossWalkHash);
        return true;
    }

    private void BeginFinalBossDeath(bool phaseOne)
    {
        currentHealth = 0f;
        if (phaseOne)
        {
            finalBossState = FinalBossState.Phase1Death;
            bossStateTimer = 3f;
        }
        else
        {
            finalBossState = FinalBossState.FinalDeathFalling;
            bossTransformDuration = Mathf.Max(0.1f, GetClipLength(finalBossDieHash, config.FinalBossDieState, 1f));
            bossStateTimer = bossTransformDuration;
            finalDeathStartY = transform.position.y;
        }
        healthBar?.SetHealth(0f, MaximumHealth);
        ClearDamageFeedback();
        isBeingKnockedBack = false;
        combatEffects?.ClearAll();
        if (bossPortal != null) Destroy(bossPortal);
        bossPortal = null;
        PlayFinalBossState(finalBossDieHash);
    }

    internal void ApplyRooted(float duration)
    {
        if (IsDead || IsUnstoppable || duration <= 0f || (IsFinalBoss && finalBossState == FinalBossState.Phase2))
            return;
        rootedUntil = Mathf.Max(rootedUntil, Time.time + duration);
    }

    /// <summary>Moves an enemy by a bounded horizontal impulse unless zombie grasp currently owns its movement.</summary>
    internal bool TryApplyKnockback(float signedDistance, float speed, float minimumX, float maximumX)
    {
        if (IsDead || IsUnstoppable || IsRooted || Mathf.Abs(signedDistance) <= 0.001f || speed <= 0f) return false;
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

        if (mushroomDetonated && mushroomAttackTimer > 0f)
        {
            mushroomAttackTimer -= deltaTime;
            if (!mushroomExplosionSpawned && mushroomAttackTimer <= mushroomAttackDuration - mushroomAttackImpactTime)
                SpawnPoisonExplosion();
            if (mushroomAttackTimer <= 0f)
            {
                mushroomAttackTimer = 0f;
                if (animator != null) PlayState(WalkState, 1f);
            }
            return false;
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
        Vector3 nextPosition = Vector3.MoveTowards(transform.position, castlePosition, effectiveMovementSpeed * deltaTime);
        if (mushroomDetonationPending && CrossesMushroomDetonationX(transform.position.x, nextPosition.x, mushroomDetonationX))
        {
            mushroomDetonationPending = false;
            mushroomDetonated = true;
            mushroomAttackDuration = GetClipLength(mushroomAttackState, "Mushroom_Attack3", 1.1f);
            mushroomAttackTimer = mushroomAttackDuration;
            PlayState(mushroomAttackState, 1f);
            return false;
        }
        transform.position = nextPosition;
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
        if (finalBossState == FinalBossState.IntroWalk)
        {
            float targetX = config.FinalBossIntroX;
            float nextX = Mathf.MoveTowards(transform.position.x, targetX, movementSpeed * deltaTime);
            transform.position = new Vector3(nextX, transform.position.y, transform.position.z);
            if (Mathf.Abs(nextX - targetX) <= 0.001f)
            {
                finalBossState = FinalBossState.IntroIdle;
                bossStateTimer = config.FinalBossIntroIdleDuration;
                PlayFinalBossState(IdleState);
            }
            else if (animator != null && animator.GetCurrentAnimatorStateInfo(0).shortNameHash != finalBossWalkHash)
                PlayFinalBossState(finalBossWalkHash);
            return false;
        }
        if (finalBossState == FinalBossState.IntroIdle)
        {
            bossStateTimer -= deltaTime;
            if (bossStateTimer <= 0f)
            {
                finalBossState = FinalBossState.Phase1;
                game?.FinalBossCombatStarted();
                PlayFinalBossState(finalBossWalkHash);
            }
            return false;
        }
        if (finalBossState == FinalBossState.PortalOpening)
        {
            bossStateTimer -= deltaTime;
            bossAttackElapsed += deltaTime;
            if (!bossPortalSpawned && bossAttackElapsed >= config.FinalBossPortalAppearDelay)
            {
                SpawnFinalBossPortal(pendingBringerPortal);
                bossPortalSpawned = true;
            }
            if (bossStateTimer <= 0f)
            {
                if (!bossPortalSpawned)
                {
                    SpawnFinalBossPortal(pendingBringerPortal);
                    bossPortalSpawned = true;
                }
                finalBossState = pendingBringerPortal ? FinalBossState.PortalTwo : FinalBossState.PortalOne;
                PlayFinalBossState(IdleState);
            }
            return false;
        }
        if (finalBossState == FinalBossState.PortalOne || finalBossState == FinalBossState.PortalTwo)
        {
            if (portalMinionsRemainingToSpawn > 0)
            {
                portalSpawnTimer -= deltaTime;
                if (portalSpawnTimer <= 0f)
                {
                    bool bringer = finalBossState == FinalBossState.PortalTwo;
                    bool spawned = SpawnNextPortalMinion(bringer);
                    if (spawned) portalMinionsRemainingToSpawn--;
                    portalSpawnTimer = bringer ? config.FinalBossSecondPortalSpawnInterval : config.FinalBossFirstPortalSpawnInterval;
                }
            }
            portalMinions.RemoveAll(minion => minion == null || minion.IsDead);
            if (portalMinionsRemainingToSpawn == 0 && portalMinions.Count == 0)
            {
                if (bossPortal != null) Destroy(bossPortal);
                bossPortal = null;
                finalBossState = FinalBossState.Phase1;
                PlayFinalBossState(finalBossWalkHash);
            }
            return false;
        }
        if (finalBossState == FinalBossState.Phase1Death)
        {
            if (animator != null)
            {
                AnimatorStateInfo deathInfo = animator.GetCurrentAnimatorStateInfo(0);
                if (deathInfo.shortNameHash == finalBossDieHash && deathInfo.normalizedTime >= 1f)
                {
                    animator.Play(finalBossDieHash, 0, 1f);
                    animator.speed = 0f;
                }
            }
            bossStateTimer -= deltaTime;
            if (bossStateTimer <= 0f)
            {
                finalBossState = FinalBossState.Transforming;
                bossTransformDuration = Mathf.Max(0.1f, GetClipLength(finalBossDieHash, config.FinalBossDieState, 1f));
                bossStateTimer = bossTransformDuration;
                phaseTransitionStartY = transform.position.y;
                if (animator != null)
                {
                    animator.Play(finalBossDieHash, 0, 1f);
                    animator.speed = 0f;
                }
            }
            return false;
        }
        if (finalBossState == FinalBossState.Transforming)
        {
            bossStateTimer -= deltaTime;
            float reverseProgress = 1f - Mathf.Clamp01(bossStateTimer / bossTransformDuration);
            if (animator != null)
            {
                animator.Play(finalBossDieHash, 0, 1f - reverseProgress);
                animator.speed = 0f;
            }
            transform.position = new Vector3(transform.position.x, phaseTransitionStartY + reverseProgress, transform.position.z);
            if (bossStateTimer <= 0f)
            {
                MaximumHealth = currentHealth = config.FinalBossPhaseTwoHealth;
                movementSpeed = config.FinalBossPhaseTwoSpeed;
                healthBar?.SetHealth(currentHealth, MaximumHealth);
                finalBossState = FinalBossState.Phase2;
                rootedUntil = 0f;
                isRooted = false;
                transform.position = new Vector3(transform.position.x, phaseTransitionStartY + 1f, transform.position.z);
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
        if (finalBossState == FinalBossState.FinalDeathFalling)
        {
            bossStateTimer -= deltaTime;
            float fallProgress = 1f - Mathf.Clamp01(bossStateTimer / bossTransformDuration);
            float y = Mathf.Lerp(finalDeathStartY, initialBossY, fallProgress);
            transform.position = new Vector3(transform.position.x, y, transform.position.z);
            if (bossStateTimer <= 0f)
            {
                transform.position = new Vector3(transform.position.x, initialBossY, transform.position.z);
                if (animator != null)
                {
                    animator.Play(finalBossDieHash, 0, 1f);
                    animator.speed = 0f;
                }
                finalBossState = FinalBossState.FinalDeath;
                bossStateTimer = 3f;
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
            if (animator != null && animator.GetCurrentAnimatorStateInfo(0).shortNameHash != AttackState)
                PlayFinalBossState(AttackState);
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

    private void BeginFinalBossPortal(bool bringers)
    {
        finalBossState = FinalBossState.PortalOpening;
        pendingBringerPortal = bringers;
        int attackOneState = Animator.StringToHash("Cthulu_Attack_1");
        bossStateTimer = Mathf.Max(0.1f, GetClipLength(attackOneState, "Cthulu_Attack_1", 1f));
        bossAttackElapsed = 0f;
        bossPortalSpawned = false;
        PlayFinalBossState(attackOneState);
    }

    private System.Collections.IEnumerator PlayFinalBossEntranceSound(AudioClip clip, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        if (this != null && !IsDead) GameSoundManager.Instance?.PlayEnemyEntrance(clip);
    }

    private void SpawnFinalBossPortal(bool bringers)
    {
        Vector3 requestedPortalPosition = transform.position + Vector3.right * config.FinalBossPortalForwardOffset;
        if (config.FinalBossPortalPrefab != null)
        {
            bossPortal = Instantiate(config.FinalBossPortalPrefab, requestedPortalPosition, Quaternion.identity);
            bossPortal.transform.position = requestedPortalPosition;
            SpriteRenderer portalRenderer = bossPortal.GetComponentInChildren<SpriteRenderer>();
            if (portalRenderer != null && actorRenderer != null)
            {
                portalRenderer.sortingLayerID = actorRenderer.sortingLayerID;
                portalRenderer.sortingOrder = actorRenderer.sortingOrder + 1;
            }
            bossPortalSpawnPosition = bossPortal.transform.position;
        }
        else bossPortalSpawnPosition = requestedPortalPosition;
        portalMinions.Clear();
        if (bringers)
        {
            portalMinionsRemainingToSpawn = config.FinalBossSecondPortalEnemyCount;
            portalSpawnTimer = 0f;
            if (portalMinionsRemainingToSpawn > 0)
            {
                if (SpawnNextPortalMinion(true)) portalMinionsRemainingToSpawn--;
                portalSpawnTimer = config.FinalBossSecondPortalSpawnInterval;
            }
        }
        else
        {
            portalMinionsRemainingToSpawn = config.FinalBossFirstPortalEnemyCount;
            portalSpawnTimer = 0f;
            if (portalMinionsRemainingToSpawn > 0)
            {
                if (SpawnNextPortalMinion(false)) portalMinionsRemainingToSpawn--;
                portalSpawnTimer = config.FinalBossFirstPortalSpawnInterval;
            }
        }
    }

    private bool SpawnNextPortalMinion(bool bringer)
    {
        EnemyConfig selected = bringer ? config.FinalBossBringerConfig :
            (Random.value < 0.5f ? config.FinalBossGoblinConfig : config.FinalBossSkeletonConfig);
        if (selected == null || selected.Prefab == null)
        {
            Debug.LogWarning("Cthulu no pudo invocar un enemigo: falta la configuración o el prefab " + (bringer ? "BringerOfDeath." : "Goblin/Skeleton."), this);
            return false;
        }
        Vector3 position = bossPortal != null ? bossPortal.transform.position : bossPortalSpawnPosition;
        Enemy spawned = game != null ? game.SpawnFinalBossMinion(selected, position) : null;
        if (spawned == null)
        {
            Debug.LogWarning("Cthulu no pudo instanciar " + selected.DisplayName + " desde su portal.", this);
            return false;
        }
        if (bossPortal != null) spawned.transform.SetParent(bossPortal.transform, true);
        SpriteRenderer minionRenderer = spawned.GetComponentInChildren<SpriteRenderer>();
        if (minionRenderer != null)
        {
            Vector3 currentPosition = spawned.transform.position;
            float visualCenterOffsetX = position.x + (bringer ? 1f : 0f) - minionRenderer.bounds.center.x;
            spawned.transform.position = new Vector3(currentPosition.x + visualCenterOffsetX, position.y, position.z);
        }
        portalMinions.Add(spawned);
        return true;
    }

    private void PlayFinalBossState(int stateHash)
    {
        if (animator == null) return;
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

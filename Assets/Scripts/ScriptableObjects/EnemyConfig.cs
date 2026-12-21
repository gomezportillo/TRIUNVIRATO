using UnityEngine;

/// <summary>Shared design values for a wave enemy. Runtime health belongs to each Enemy.</summary>
[CreateAssetMenu(fileName = "EnemyConfig", menuName = "TRIUNVIRATO/Combat/Enemy Config")]
public sealed class EnemyConfig : ScriptableObject
{
    [SerializeField] private string id;
    [SerializeField] private string displayName;
    [SerializeField] private Enemy prefab;
    [SerializeField, Min(0.1f)] private float maximumHealth = 25f;
    [SerializeField, Min(0f)] private float additionalHealthPerWave = 7f;
    [SerializeField, Min(0f)] private float healthGrowthPerWave = 0.05f;
    [SerializeField, Min(0f)] private float movementSpeed = 0.95f;
    [SerializeField, Range(0f, 100f), Tooltip("Porcentaje de ralentización que recibe este enemigo al sufrir daño.")]
    private float slowPercentage = 50f;
    [SerializeField, Min(0f), Tooltip("Duración de la ralentización al recibir daño, en segundos.")]
    private float slowDuration = 0.2f;
    [SerializeField, Min(0f)] private float speedGrowthPerWave = 0.05f;
    [SerializeField, Min(1f), Tooltip("Límite de velocidad respecto a la velocidad base, para evitar que oleadas tardías se vuelvan incontrolables.")]
    private float maximumSpeedMultiplier = 2f;
    [SerializeField, Min(0f)] private float castleDamagePerAttack = 12f;
    [SerializeField, Min(0.1f)] private float castleAttackInterval = 2f;
    [SerializeField, Min(0f)] private float initialIdleDuration = 0.15f;
    [SerializeField, Min(0.01f)] private float visualScale = 0.5f;
    [Header("Animación")]
    [SerializeField] private string idleAnimationState = "Idle";
    [SerializeField] private string walkAnimationState = "Walk";
    [SerializeField] private string takeHitAnimationState = "Take Hit";
    [SerializeField] private string deathAnimationState = "Death";
    [SerializeField] private string attackAnimationState = "Attack";
    [SerializeField, Min(0f), Tooltip("Experiencia base concedida por este enemigo a cada héroe.")]
    private float experienceReward = 10f;
    [SerializeField, Tooltip("Sonido reproducido una sola vez cuando este enemigo muere.")]
    private AudioClip deathSound;
    [Header("Barra de vida")]
    [SerializeField, Min(0.01f), Tooltip("Longitud de la barra en unidades de mundo.")] private float healthBarLength = 0.3f;
    [SerializeField, Min(0.001f), Tooltip("Altura de la barra en unidades de mundo.")] private float healthBarHeight = 0.03f;
    [SerializeField, Tooltip("Desplazamiento vertical respecto al sprite, en unidades de mundo. Puede ser negativo.")] private float healthBarOffset = 0.03f;
    [SerializeField, Min(0.1f)] private float deathAnimationFallbackSeconds = 1f;
    [Header("Boss final")]
    [SerializeField] private bool finalBoss;
    [SerializeField] private string finalBossWalkState = "FinalBoss_Walk";
    [SerializeField] private string finalBossTransformState = "FinalBoss_Transform";
    [SerializeField] private string finalBossFlyState = "FinalBoss_Fly";
    [SerializeField] private string finalBossDieState = "FinalBoss_Die";
    [SerializeField] private AudioClip finalBossEntranceSound;
    [SerializeField, Min(0f)] private float finalBossEntranceSoundDelay = 2f;
    [SerializeField] private float finalBossIntroX = 7f;
    [SerializeField, Min(0f)] private float finalBossIntroIdleDuration = 2f;
    [SerializeField, Min(0f), Tooltip("Tiempo desde que empieza Cthulu_Attack_1 hasta que aparece el portal, en segundos.")] private float finalBossPortalAppearDelay = 0.1f;
    [SerializeField] private GameObject finalBossPortalPrefab;
    [SerializeField] private EnemyConfig finalBossGoblinConfig;
    [SerializeField] private EnemyConfig finalBossSkeletonConfig;
    [SerializeField, Min(0)] private int finalBossFirstPortalEnemyCount = 30;
    [SerializeField, Min(0f)] private float finalBossFirstPortalSpawnInterval = 0.5f;
    [SerializeField] private EnemyConfig finalBossBringerConfig;
    [SerializeField, Min(0)] private int finalBossSecondPortalEnemyCount = 3;
    [SerializeField, Min(0f)] private float finalBossSecondPortalSpawnInterval = 1f;
    [SerializeField, Min(0f)] private float finalBossPortalForwardOffset = 1.5f;
    [SerializeField, Min(0.1f)] private float finalBossPhaseTwoHealth = 10000f;
    [SerializeField, Min(0f)] private float finalBossPhaseTwoSpeed = 0.3f;

    public string Id => id;
    public string DisplayName => displayName;
    public Enemy Prefab => prefab;
    public float CastleAttackInterval => castleAttackInterval;
    public float SlowPercentage => Mathf.Clamp(slowPercentage, 0f, 100f);
    public float SlowDuration => Mathf.Max(0f, slowDuration);
    public float InitialIdleDuration => initialIdleDuration;
    public float VisualScale => visualScale;
    public string IdleAnimationState => idleAnimationState;
    public string WalkAnimationState => walkAnimationState;
    public string TakeHitAnimationState => takeHitAnimationState;
    public string DeathAnimationState => deathAnimationState;
    public string AttackAnimationState => attackAnimationState;
    public float ExperienceReward => experienceReward;
    public AudioClip DeathSound => deathSound;
    public float HealthBarLength => healthBarLength;
    public float HealthBarHeight => healthBarHeight;
    public float HealthBarOffset => healthBarOffset;
    public float DeathAnimationFallbackSeconds => deathAnimationFallbackSeconds;
    public bool IsFinalBoss => finalBoss;
    public string FinalBossWalkState => finalBossWalkState;
    public string FinalBossTransformState => finalBossTransformState;
    public string FinalBossFlyState => finalBossFlyState;
    public string FinalBossDieState => finalBossDieState;
    public AudioClip FinalBossEntranceSound => finalBossEntranceSound;
    public float FinalBossEntranceSoundDelay => finalBossEntranceSoundDelay;
    public float FinalBossIntroX => finalBossIntroX;
    public float FinalBossIntroIdleDuration => finalBossIntroIdleDuration;
    public float FinalBossPortalAppearDelay => finalBossPortalAppearDelay;
    public GameObject FinalBossPortalPrefab => finalBossPortalPrefab;
    public EnemyConfig FinalBossGoblinConfig => finalBossGoblinConfig;
    public EnemyConfig FinalBossSkeletonConfig => finalBossSkeletonConfig;
    public int FinalBossFirstPortalEnemyCount => finalBossFirstPortalEnemyCount;
    public float FinalBossFirstPortalSpawnInterval => finalBossFirstPortalSpawnInterval;
    public EnemyConfig FinalBossBringerConfig => finalBossBringerConfig;
    public int FinalBossSecondPortalEnemyCount => finalBossSecondPortalEnemyCount;
    public float FinalBossSecondPortalSpawnInterval => finalBossSecondPortalSpawnInterval;
    public float FinalBossPortalForwardOffset => finalBossPortalForwardOffset;
    public float FinalBossPhaseTwoHealth => finalBossPhaseTwoHealth;
    public float FinalBossPhaseTwoSpeed => finalBossPhaseTwoSpeed;

    public float GetMaximumHealth(int wave)
    {
        int waveIndex = Mathf.Max(0, wave - 1);
        float health = (maximumHealth + additionalHealthPerWave * waveIndex) *
                       Mathf.Pow(1f + healthGrowthPerWave, waveIndex);
        return health;
    }

    public float GetMovementSpeed(int wave)
    {
        int waveIndex = Mathf.Max(0, wave - 1);
        float speedMultiplier = Mathf.Min(Mathf.Pow(1f + speedGrowthPerWave, waveIndex), maximumSpeedMultiplier);
        return movementSpeed * speedMultiplier;
    }

    public float GetCastleDamage() => castleDamagePerAttack;
}

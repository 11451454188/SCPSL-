using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.Handlers;
using LabApi.Loader.Features.Plugins;
using LabApi.Features.Wrappers;
using PlayerRoles;
using System.Collections.Generic;
using System.Linq;
using System;
using LabApi.Features.Extensions;
using Interactables.Interobjects.DoorUtils;
using MEC;
using UnityEngine;
using Scp914;
using MapGeneration;
using CustomPlayerEffects;
using System.IO;
using HintServiceMeow;
using HintServiceMeow.Core.Models.Hints;
using HintServiceMeow.Core.Enum;
using HintServiceMeow.Core.Utilities;
using Exiled.Loader.GHApi.Settings;

namespace ClassLibrary6
{
    // 等级系统数据结构
    public class PlayerLevelData
    {
        public string UserId { get; set; }
        public string PlayerName { get; set; }
        public int Level { get; set; }
        public int Experience { get; set; }
        public int TotalKills { get; set; }
        public int TotalEscapes { get; set; }
        public int ScpKills { get; set; }
        public int HumanKills { get; set; }
        
        // VIP系统字段
        public bool IsVip { get; set; } = false;
        public string VipType { get; set; } = "None"; // "Gold", "Platinum", "Diamond"
    }

    public class WelcomePlugin : Plugin
    {
        public override string Name => "咕咕嘎嘎服务器插件测试版";
        public override string Author => "XK";
        public override string Description => "是否启用朱壹";

        public override System.Version Version => new System.Version(1, 0, 0);
        public override System.Version RequiredApiVersion => new System.Version(1, 1, 3);

        public static WelcomePlugin Instance { get; private set; }

        // 检查谁是内鬼模式是否开启
        private bool IsSSNGModeEnabled()
        {
            try
            {
                // 直接访问SSNGPlugin的公共属性
                return SSNGPlugin.Instance != null && SSNGPlugin.Instance.IsSSNGModeActive;
            }
            catch
            {
                // 如果获取失败，默认返回false
                return false;
            }
        }

        public override void Enable()
        {
            PlayerEvents.Joined += OnPlayerJoined;
            PlayerEvents.Hurting += OnPlayerHurting;
            ServerEvents.CommandExecuting += OnCommandExecuting;
            PlayerEvents.PickingUpItem += OnPickingUpItem;
            PlayerEvents.PickedUpItem += OnPlayerPickedUpItem; // 新增：监听物品拾取完成事件
            PlayerEvents.UsedItem += OnPlayerUsedItem; // 新增：监听物品使用事件
            PlayerEvents.FlippingCoin += OnPlayerFlippingCoin; // SCP-999硬币抛出检测
            PlayerEvents.FlippedCoin += OnPlayerFlippedCoin; // SCP-999硬币抛出完成检测
            PlayerEvents.DroppingItem += OnPlayerDroppingItem; // SCP-999禁止丢弃物品检测
            ServerEvents.RoundStarted += OnRoundStarted;
            PlayerEvents.InteractingDoor += OnPlayerInteractingDoor;
            
            PlayerEvents.ChangedRole += OnPlayerChangedRole;
            PlayerEvents.Dying += OnPlayerDying;
            ServerEvents.RoundEnded += OnRoundEnded;
            ServerEvents.RoundEndingConditionsCheck += OnRoundEndingConditionsCheck;

            // 启动SCP-914状态检测循环
            StartScp914StatusDetection();


            // 启动定期提示系统
            StartPeriodicTipsSystem();

            // 启动SCP治疗系统
            StartScpHealSystem();
            StartSealTeamHealSystem();
            StartScp999HealSystem();
            StartCnxHealSystem();
            
            // 初始化等级系统
            LoadPlayerLevelData();
            
            // 初始化VIP系统
            LoadVipData();
            
            // 启动角色检测系统
            StartRoleDetectionSystems();
            
            // 启动友利奈绪回血系统
            StartYuriNaoHealSystem();
            
            // 启动无限体力系统
            StartInfiniteStaminaSystem();
        }

        public override void Disable()
        {
            PlayerEvents.Joined -= OnPlayerJoined;
            PlayerEvents.Hurting -= OnPlayerHurting;
            ServerEvents.CommandExecuting -= OnCommandExecuting;
            PlayerEvents.PickingUpItem -= OnPickingUpItem;
            PlayerEvents.PickedUpItem -= OnPlayerPickedUpItem; // 新增：取消监听物品拾取完成事件
            PlayerEvents.UsedItem -= OnPlayerUsedItem; // 取消监听物品使用事件
            PlayerEvents.FlippingCoin -= OnPlayerFlippingCoin; // SCP-999硬币抛出检测
            PlayerEvents.FlippedCoin -= OnPlayerFlippedCoin; // SCP-999硬币抛出完成检测
            PlayerEvents.DroppingItem -= OnPlayerDroppingItem; // SCP-999禁止丢弃物品检测
            ServerEvents.RoundStarted -= OnRoundStarted;
            PlayerEvents.InteractingDoor -= OnPlayerInteractingDoor;
            
            PlayerEvents.ChangedRole -= OnPlayerChangedRole;
            PlayerEvents.Dying -= OnPlayerDying;
            ServerEvents.RoundEnded -= OnRoundEnded;
            ServerEvents.RoundEndingConditionsCheck -= OnRoundEndingConditionsCheck;
            
            // 保存等级系统数据
            SavePlayerLevelData();
            
            // 停止所有常亮显示
            foreach (var coroutine in playerDisplayCoroutines.Values)
            {
                Timing.KillCoroutines(coroutine);
            }
            playerDisplayCoroutines.Clear();

            // 停止所有治疗协程
            Timing.KillCoroutines("Scp999HealCoroutine");
            Timing.KillCoroutines("SealTeamHealCoroutine");
            Timing.KillCoroutines("ScpHealCoroutine");
            Timing.KillCoroutines("CnxHealCoroutine");

            // 重置协程运行状态
            scpHealCoroutineRunning = false;
            sealTeamHealCoroutineRunning = false;
            cnxHealCoroutineRunning = false;

            // 停止其他可能的协程
            Timing.KillCoroutines("Scp914StatusDetection");
            Timing.KillCoroutines("PeriodicTipsCoroutine");
            Timing.KillCoroutines("ViagraHintCoroutine");
            Timing.KillCoroutines("TutorialFactionCheckCoroutine");
            
            // 停止角色检测系统
            Timing.KillCoroutines("CnxDetectionCoroutine");
            Timing.KillCoroutines("YuriNaoDetectionCoroutine");
            Timing.KillCoroutines("Scp520WeakDetectionCoroutine");
            
            // 停止友利奈绪回血系统
            Timing.KillCoroutines("YuriNaoHealCoroutine");
            
            // 停止无限体力系统
            Timing.KillCoroutines("InfiniteStaminaCoroutine");
            
            // 清理角色检测数据
            CleanupRoleDetectionData();
            
            // 清理SCP-207检测系统数据
            playerDamageHistory.Clear();
            lastScp207DamageTime.Clear();
            scp207DamageCount.Clear();
        }

        // -------------------- 入服欢迎插件 --------------------

        // 在ClassD出生点生成12倍SCP-500
        private void SpawnViagraAtClassDSpawn()
        {
            try
            {
                // 使用正确的房间名称
                var classDRooms = Room.Get(MapGeneration.RoomName.LczClassDSpawn);
                var classDRoom = classDRooms?.FirstOrDefault();
                if (classDRoom != null)
                {
                    var basePosition = classDRoom.Position;

                    // 在房间中心生成一个12倍大小的SCP-500
                    var position = basePosition + new Vector3(0f, 1f, 0f); // 中心位置，抬高1格

                    // 创建12倍大小的SCP-500
                    var giantScale = new Vector3(12f, 12f, 12f);
                    var pickup = Pickup.Create(ItemType.SCP500, position, Quaternion.identity, giantScale);
                    if (pickup != null)
                    {
                        pickup.Spawn();

                        // 记录SCP-500的序列号
                        try
                        {
                            var serialProp = pickup.GetType().GetProperty("Serial");
                            if (serialProp != null)
                            {
                                var serial = serialProp.GetValue(pickup);
                                if (serial is ushort serialValue)
                                {
                                    groundViagraSerials.Add(serialValue);
                                }
                            }
                            else
                            {
                                // 静默处理没有Serial属性
                            }
                        }
                        catch (System.Exception ex)
                        {
                            // 静默处理序列号获取失败
                        }
                    }

                }
                else
                {
                }
            }
            catch (System.Exception ex)
            {
            }
        }

        // 生成超大物品
        private void SpawnGiantItems()
        {
            try
            {
                // 在EzGateA和EzGateB生成超大SCP-500
                SpawnGiantScp500AtRoom("EzGateA");
                SpawnGiantScp500AtRoom("EzGateB");

                // 在HczCheckpointToEntranceZone生成超大SCP-1853
                SpawnGiantScp1853AtRoom("HczCheckpointToEntranceZone");

                // 在ClassD出生点生成4只伟哥
                SpawnViagraAtClassDSpawn();

            }
            catch (System.Exception ex)
            {
            }
        }

        // 在指定房间生成超大SCP-500
        private void SpawnGiantScp500AtRoom(string roomName)
        {
            try
            {
                // 根据房间名称查找房间
                var rooms = Room.Get(FacilityZone.Entrance);
                var room = rooms?.FirstOrDefault(r => r.Name.ToString().Contains(roomName));

                if (room != null)
                {
                    var position = room.Position;
                    // 稍微抬高一点，避免卡在地面
                    position.y += 1f;

                    // 创建超大SCP-500 (13倍大小)
                    var giantScale = new Vector3(13f, 13f, 13f);
                    var pickup = Pickup.Create(ItemType.SCP500, position, Quaternion.identity, giantScale);
                    if (pickup != null)
                    {
                        pickup.Spawn();

                        // 记录位置
                        if (roomName.Contains("EzGateA"))
                        {
                            giantScp500Position1 = position;
                        }
                        else if (roomName.Contains("EzGateB"))
                        {
                            giantScp500Position2 = position;
                        }

                    }
                }
                else
                {
                }
            }
            catch (System.Exception ex)
            {
            }
        }

        // 在指定房间生成超大SCP-1853
        private void SpawnGiantScp1853AtRoom(string roomName)
        {
            try
            {
                // 根据房间名称查找房间
                var rooms = Room.Get(FacilityZone.HeavyContainment);
                var room = rooms?.FirstOrDefault(r => r.Name.ToString().Contains(roomName));

                if (room != null)
                {
                    var position = room.Position;
                    // 稍微抬高一点，避免卡在地面
                    position.y += 1f;

                    // 创建超大SCP-1853 (5倍大小)
                    var giantScale = new Vector3(5f, 5f, 5f);
                    var pickup = Pickup.Create(ItemType.SCP1853, position, Quaternion.identity, giantScale);
                    if (pickup != null)
                    {
                        pickup.Spawn();

                        // 记录位置
                        giantScp1853Position = position;

                    }
                }
                else
                {
                }
            }
            catch (System.Exception ex)
            {
            }
        }

        private void SendWelcomeBroadcast(Player player)
        {
            try
            {
                if (player == null) return;

                // 获取玩家名字
                var playerName = player.Nickname ?? player.DisplayName ?? $"玩家{player.PlayerId}";

                // 构建欢迎消息
                string welcomeMessage;
                if (IsVip(player))
                {
                    // VIP显示：<b>欢迎尊贵的VIP玩家<color=yellow>【玩家名称】</color>来到<color=#FF0000>咕咕嘎嘎服务器</color></b>
                    welcomeMessage = $"<b>欢迎尊贵的VIP玩家<color=yellow>【{playerName}】</color>来到<color=#FF0000>咕咕嘎嘎服务器</color></b>";
                }
                else
                {
                    // 正常人显示：欢迎玩家<color=green>【玩家名称】</color>进入<color=#00FFFF>咕咕嘎嘎服务器</color>
                    welcomeMessage = $"欢迎玩家<color=green>【{playerName}】</color>进入<color=#00FFFF>咕咕嘎嘎服务器</color>";
                }

                // 如果当前有欢迎broadcast在显示，先清除它
                if (isWelcomeBroadcastActive)
                {
                    LabApi.Features.Wrappers.Server.ClearBroadcasts();
                }

                // 发送broadcast给所有玩家，确保至少显示1秒
                LabApi.Features.Wrappers.Server.SendBroadcast(welcomeMessage, (ushort)5, Broadcast.BroadcastFlags.Normal, true);

                // 标记当前有欢迎broadcast在显示
                isWelcomeBroadcastActive = true;

                // 5秒后重置状态
                Timing.CallDelayed(5f, () => {
                    isWelcomeBroadcastActive = false;
                });
            }
            catch (System.Exception ex)
            {
            }
        }

        private void OnPlayerJoined(PlayerJoinedEventArgs ev)
        {
            // 入服欢迎broadcast（所有玩家可见）
            SendWelcomeBroadcast(ev.Player);

            // 显示观察者字幕（如果玩家是观察者）
            ShowWelcomeSubtitle(ev.Player);

            // 只有在等待开局时才显示欢迎hint和添加玩家到欢迎列表
            // 等待开局时才显示欢迎信息
            if (!isPreRoundWelcomeHintActive)
            {
                StartPreRoundWelcomeHint();
            }

            // 将玩家添加到欢迎列表
            if (!preRoundWelcomePlayers.Contains(ev.Player))
            {
                preRoundWelcomePlayers.Add(ev.Player);
            }
            
            // 启动玩家的常亮显示
            StartPlayerDisplay(ev.Player);
        }

        // -------------------- 朱壹角色实现 --------------------

        private readonly HashSet<int> zhuYiPlayerIds = new HashSet<int>();

        // -------------------- 小偷角色实现 --------------------
        
        private readonly HashSet<int> thiefPlayerIds = new HashSet<int>();
        private Dictionary<int, List<ItemType>> stolenItems = new Dictionary<int, List<ItemType>>(); // 记录每个小偷偷取的物品
        
        // 小偷HSM hint管理
        private Dictionary<string, Hint> thiefHints = new Dictionary<string, Hint>(); // 玩家UserId -> 小偷hint

        // -------------------- SCP-520角色实现 --------------------
        
        private readonly HashSet<int> scp520PlayerIds = new HashSet<int>();
        private Dictionary<int, int> scp520Bonds = new Dictionary<int, int>(); // SCP520 PlayerId -> 羁绊 PlayerId
        private Dictionary<int, int> bondToScp520 = new Dictionary<int, int>(); // 羁绊 PlayerId -> SCP520 PlayerId
        private Dictionary<string, Hint> scp520Hints = new Dictionary<string, Hint>(); // 玩家UserId -> SCP520 hint
        private Dictionary<string, CoroutineHandle> scp520Coroutines = new Dictionary<string, CoroutineHandle>(); // 玩家UserId -> 协程
        private Dictionary<int, float> scp520RewardTimers = new Dictionary<int, float>(); // SCP520 PlayerId -> 奖励计时器

        // SCP-914状态提示相关数据
        private HashSet<int> playersInScp914Area = new HashSet<int>();


        // 定期提示系统相关数据
        private bool isPeriodicTipsActive = false;
        private float roundStartTimeForTips = 0f;


        // 教程角色独立阵营系统相关数据
        private bool tutorialFactionLockActive = false; // 跟踪我们是否主动锁定了游戏
        private bool lastTutorialFactionStatus = false; // 跟踪上次的状态，用于避免重复提示
        private bool lastRoundEndingPrevented = false; // 跟踪上次是否阻止了回合结束
        private bool hasShownFirstDetectionLog = false; // 跟踪是否已显示第一次检测日志

        private bool IsZhuYi(Player player)
        {
            return player != null && zhuYiPlayerIds.Contains(player.PlayerId);
        }

        private void AssignZhuYi(Player player)
        {
            if (player == null) return;

            // 切换为教程角色
            player.SetRole(RoleTypeId.Tutorial, RoleChangeReason.Respawn, RoleSpawnFlags.All);

            // 记录为朱壹
            zhuYiPlayerIds.Add(player.PlayerId);

            // 设置血量 2500
            player.MaxHealth = 2500f;
            player.Health = 2500f;

            // 名称（红色）
            player.DisplayName = "<color=#FF0000>朱壹</color>";

            // 清理背包并发放物品
            TryClearInventory(player);
            GiveZhuYiLoadout(player);

            // 提示"你是朱壹"40秒
            player.SendHint("你是朱壹", 40f);
        }

        private void TryClearInventory(Player player)
        {
            // 简化处理：丢弃所有现有物品（若 API 有暴露更直接的清理可替换）
            player.DropEverything();
        }

        private void GiveZhuYiLoadout(Player player)
        {

            player.AddItem(ItemType.Flashlight, InventorySystem.Items.ItemAddReason.AdminCommand);
            player.AddItem(ItemType.KeycardO5, InventorySystem.Items.ItemAddReason.AdminCommand);
            player.AddItem(ItemType.GunE11SR, InventorySystem.Items.ItemAddReason.AdminCommand);
            player.AddItem(ItemType.SCP018, InventorySystem.Items.ItemAddReason.AdminCommand);

            player.AddAmmo(ItemType.Ammo556x45, 120);
            player.AddAmmo(ItemType.Ammo9x19, 60);
        }


        private Dictionary<int, List<DamageRecord>> playerDamageHistory = new Dictionary<int, List<DamageRecord>>();
        private Dictionary<int, DateTime> lastScp207DamageTime = new Dictionary<int, DateTime>();
        private Dictionary<int, int> scp207DamageCount = new Dictionary<int, int>();
        private bool scp207DetectionEnabled = true;
        private float scp207DetectionThreshold = 0.8f; 
        private int maxDamageHistorySize = 50; 
        private float scp207DamageInterval = 2.0f; 
        private float scp207DamageAmount = 1.0f;

        // 伤害记录结构
        private struct DamageRecord
        {
            public DateTime Timestamp;
            public float Amount;
            public string HandlerType;
            public string HandlerString;
            public bool IsScp207Suspected;
            public float Confidence;
        }

        // SCP-207伤害特征
        private readonly string[] scp207HandlerPatterns = {
            "Scp207", "SCP207", "SCP-207", "207",
            "EffectOnly", "StatusEffect", "PlayerEffect",
            "Coke", "Cola", "Soda", "Drink"
        };

        private readonly float[] scp207DamageAmounts = { 0.5f, 1.0f, 1.5f, 2.0f, 2.5f, 3.0f, 3.5f, 4.0f };
        private readonly float[] scp207Intervals = { 1.0f, 1.5f, 2.0f, 2.5f, 3.0f };

        private void OnPlayerHurting(PlayerHurtingEventArgs ev)
        {
            var attacker = ev.Attacker;
            var victim = ev.Player;

            // SCP-207伤害检测和拦截系统
            if (scp207DetectionEnabled && victim != null)
            {
                if (DetectAndInterceptScp207Damage(ev, victim))
                {
                    return; // 如果是SCP-207伤害且被拦截，直接返回
                }
            }
            if (victim != null && IsScp181(victim))
            {
                if (HandleScp181LuckyDodge(victim))
                {
                    ev.IsAllowed = false; // 阻止伤害
                    return;
                }
            }

            // 朱壹受到伤害时：伤害>=10 改为只扣10滴血；伤害<10 正常扣
            if (victim != null && IsZhuYi(victim))
            {
                // 由于未公开可直接修改伤害数值，这里采用：当原始伤害>=10 时，取消事件并手动扣 10 点血
                var estimatedDamage = GetEstimatedDamage(ev);
                if (estimatedDamage >= 10f)
                {
                    // 取消原伤害
                    SetEventCanceled(ev);
                    // 手动扣血
                    victim.Health = System.Math.Max(0f, victim.Health - 10f);
                }
                // 否则（<10）走原流程
            }

            // 朱壹用突击步枪攻击他人：受击者附加减速 10 秒
            if (attacker != null && IsZhuYi(attacker))
            {
                if (IsHoldingAssaultRifle(attacker))
                {
                    ApplySlowEffect(victim, 10f);
                }
            }

            // SCP-CN-X：SCP 阵营玩家无法对其造成伤害；否则伤害最高扣 10 点
            if (victim != null && IsCnx(victim))
            {
                // 检查攻击者是否是教程角色（友利奈绪等），教程角色可以对CNX造成正常伤害
                if (attacker != null && attacker.Role == RoleTypeId.Tutorial)
                {
                    // 教程角色对CNX造成正常伤害，不做任何限制
                    return;
                }
                
                // 若攻击者是 SCP 阵营，则完全免疫
                try
                {
                    if (attacker != null && RoleExtensions.IsScp(attacker.Role))
                    {
                        SetEventCanceled(ev);
                        return;
                    }
                }
                catch { }

                // 检查是否是核弹伤害
                try
                {
                    var damageHandler = ev.DamageHandler;
                    if (damageHandler != null)
                    {
                        var handlerType = damageHandler.GetType().Name;
                        var handlerString = damageHandler.ToString();

                        // 检查是否是核弹伤害
                        if (handlerType.Contains("Warhead") || handlerType.Contains("Nuke") ||
                            handlerString.Contains("Warhead") || handlerString.Contains("Nuke") ||
                            handlerString.Contains("核弹") || handlerString.Contains("Nuclear"))
                        {
                            // 核弹伤害时正常死亡，不限制伤害
                            return;
                        }
                    }
                }
                catch { }

                // 如果血量已经很低（<=10），允许正常死亡
                if (victim.Health <= 10f)
                {
                    // 允许正常死亡，不限制伤害
                    return;
                }

                // 非教程角色、非SCP、非核弹的伤害，限制为每次最多扣10HP
                var estimated = GetEstimatedDamage(ev);
                if (estimated > 10f)
                {
                    SetEventCanceled(ev);
                    victim.Health = Math.Max(0f, victim.Health - 10f);
                }
            }

            // 友利奈绪：所有SCP无法攻击友利奈绪
            if (victim != null && IsYuriNao(victim))
            {
                // 检查攻击者是否是SCP
                try
                {
                    if (attacker != null && RoleExtensions.IsScp(attacker.Role))
                    {
                        SetEventCanceled(ev);
                        return;
                    }
                }
                catch { }
            }

            // SCP-CN-X 攻击 SCP：CNX 无法攻击 SCP
            if (attacker != null && IsCnx(attacker) && victim != null)
            {
                try
                {
                    if (RoleExtensions.IsScp(victim.Role))
                    {
                        // CNX 无法攻击 SCP
                        SetEventCanceled(ev);
                        return;
                    }
                }
                catch { }
            }

            // SCP-CN-X 攻击：为受击者附加减速 0.5 秒
            if (attacker != null && IsCnx(attacker) && victim != null)
            {
                ApplyCnxSlowEffect(victim, 0.5f);
            }

            // SCP-076-2 囚鸟击中：恢复10HP生命值
            if (attacker != null && IsScp076(attacker) && victim != null)
            {
                // 检查是否使用囚鸟攻击
                if (IsHoldingJailbird(attacker))
            {
                try
                {
                        // 恢复10HP生命值，不超过最大生命值
                        var healAmount = 30f;
                        var newHealth = Math.Min(attacker.MaxHealth, attacker.Health + healAmount);
                        attacker.Health = newHealth;

                        // 只记录日志，不提示玩家
                    }
                    catch (System.Exception ex)
                    {
                    }
                }
            }

            // 无牙仔：无法攻击D级人员和混沌分裂者
            if (attacker != null && IsToothless(attacker) && victim != null)
            {
                // 检查受害者是否是D级人员或混沌分裂者
                if (victim.Role == RoleTypeId.ClassD || victim.Role == RoleTypeId.ChaosRifleman || victim.Role == RoleTypeId.ChaosMarauder)
                {
                    // 阻止攻击
                            SetEventCanceled(ev);
                    attacker.SendHint("你想干什么？叛变？", 2f);
                            return;
                }
            }

        }

        // SCP-207伤害检测和拦截核心方法（简化版）
        private bool DetectAndInterceptScp207Damage(PlayerHurtingEventArgs ev, Player victim)
        {
            try
            {
                var damageHandler = ev.DamageHandler;
                if (damageHandler == null) return false;

                // 获取伤害信息
                var handlerType = damageHandler.GetType().Name;
                var handlerString = damageHandler.ToString();
                var damageAmount = GetDamageAmount(damageHandler);

                // 简化检测：直接检查是否包含SCP-207相关关键词
                bool isScp207Damage = false;
                
                // 检查处理器类型和字符串
                foreach (var pattern in scp207HandlerPatterns)
                {
                    if (handlerType.Contains(pattern) || handlerString.Contains(pattern))
                    {
                        isScp207Damage = true;
                        break;
                    }
                }

                // 检查伤害量是否在SCP-207范围内
                if (!isScp207Damage)
                {
                    foreach (var amount in scp207DamageAmounts)
                    {
                        if (Math.Abs(damageAmount - amount) < 0.1f)
                        {
                            isScp207Damage = true;
                            break;
                        }
                    }
                }

                // 如果是SCP-207伤害，直接拦截
                if (isScp207Damage)
                {
                    ev.IsAllowed = false; // 阻止伤害
                    
                    // 记录日志
                    LabApi.Features.Console.Logger.Info($"[SCP-207拦截] 玩家 {victim.Nickname} 的SCP-207伤害被拦截 " +
                        $"(处理器: {handlerType}, 伤害量: {damageAmount})");
                    
                    return true;
                }

                return false;
                }
                catch (System.Exception ex)
                {
                LabApi.Features.Console.Logger.Error($"[SCP-207检测] 检测失败: {ex.Message}");
                return false;
            }
        }

        // 记录伤害信息
        private void RecordDamage(int playerId, float amount, string handlerType, string handlerString)
        {
            if (!playerDamageHistory.ContainsKey(playerId))
            {
                playerDamageHistory[playerId] = new List<DamageRecord>();
            }

            var record = new DamageRecord
            {
                Timestamp = DateTime.Now,
                Amount = amount,
                HandlerType = handlerType,
                HandlerString = handlerString,
                IsScp207Suspected = false,
                Confidence = 0f
            };

            playerDamageHistory[playerId].Add(record);

            // 限制历史记录大小
            if (playerDamageHistory[playerId].Count > maxDamageHistorySize)
            {
                playerDamageHistory[playerId].RemoveAt(0);
            }
        }

        // 计算SCP-207伤害置信度
        private float CalculateScp207Confidence(int playerId, float damageAmount, string handlerType, string handlerString)
        {
            float confidence = 0f;

            // 1. 检查伤害处理器类型和字符串
            confidence += CheckHandlerPatterns(handlerType, handlerString) * 0.4f;

            // 2. 检查伤害量
            confidence += CheckDamageAmount(damageAmount) * 0.2f;

            // 3. 检查伤害间隔
            confidence += CheckDamageInterval(playerId) * 0.2f;

            // 4. 检查伤害模式
            confidence += CheckDamagePattern(playerId) * 0.2f;

            return Math.Min(confidence, 1.0f);
        }

        // 检查伤害处理器模式
        private float CheckHandlerPatterns(string handlerType, string handlerString)
        {
            float score = 0f;
            int matches = 0;

            foreach (var pattern in scp207HandlerPatterns)
            {
                if (handlerType.Contains(pattern) ||
                    handlerString.Contains(pattern))
                {
                    matches++;
                }
            }

            score = Math.Min(matches / (float)scp207HandlerPatterns.Length, 1.0f);
            return score;
        }

        // 检查伤害量
        private float CheckDamageAmount(float damageAmount)
        {
            foreach (var amount in scp207DamageAmounts)
            {
                if (Math.Abs(damageAmount - amount) < 0.1f)
                {
                    return 1.0f;
                }
            }
            return 0f;
        }

        // 检查伤害间隔
        private float CheckDamageInterval(int playerId)
        {
            if (!lastScp207DamageTime.ContainsKey(playerId))
            {
                lastScp207DamageTime[playerId] = DateTime.Now;
                return 0.5f; // 首次伤害给中等置信度
            }

            var timeSinceLastDamage = (DateTime.Now - lastScp207DamageTime[playerId]).TotalSeconds;
            
            foreach (var interval in scp207Intervals)
            {
                if (Math.Abs(timeSinceLastDamage - interval) < 0.5f)
                {
                    lastScp207DamageTime[playerId] = DateTime.Now;
                    return 1.0f;
                }
            }

            return 0f;
        }

        // 检查伤害模式
        private float CheckDamagePattern(int playerId)
        {
            if (!playerDamageHistory.ContainsKey(playerId) || playerDamageHistory[playerId].Count < 3)
            {
                return 0f;
            }

            var recentDamages = playerDamageHistory[playerId].Skip(Math.Max(0, playerDamageHistory[playerId].Count - 5)).ToList();
            int consistentCount = 0;

            // 检查最近伤害的一致性
            for (int i = 1; i < recentDamages.Count; i++)
            {
                var current = recentDamages[i];
                var previous = recentDamages[i - 1];
                
                var timeDiff = (current.Timestamp - previous.Timestamp).TotalSeconds;
                var amountDiff = Math.Abs(current.Amount - previous.Amount);

                // 检查时间和伤害量的一致性
                if (timeDiff >= 1.0f && timeDiff <= 3.0f && amountDiff < 0.5f)
                {
                    consistentCount++;
                }
            }

            return Math.Min(consistentCount / (float)(recentDamages.Count - 1), 1.0f);
        }

        // 拦截SCP-207伤害
        private void InterceptScp207Damage(PlayerHurtingEventArgs ev, Player victim, float confidence, string handlerType)
        {
            ev.IsAllowed = false; // 阻止伤害
            
            // 更新统计
            if (!scp207DamageCount.ContainsKey(victim.PlayerId))
            {
                scp207DamageCount[victim.PlayerId] = 0;
            }
            scp207DamageCount[victim.PlayerId]++;

            // 记录日志
            LabApi.Features.Console.Logger.Info($"[SCP-207拦截] 玩家 {victim.Nickname} 的SCP-207伤害被拦截 " +
                $"(置信度: {confidence:F2}, 处理器: {handlerType}, 拦截次数: {scp207DamageCount[victim.PlayerId]})");

            // 可选：给玩家提示
            if (scp207DamageCount[victim.PlayerId] <= 3) // 只在前3次拦截时提示
            {
                //victim.SendHint($"<color=#00FF00>SCP-207伤害已被拦截</color>\n<size=20>置信度: {confidence:F1}</size>", 2f);
            }
        }

        // 获取伤害量（通过反射）
        private float GetDamageAmount(PlayerStatsSystem.DamageHandlerBase damageHandler)
                {
                    try
                    {
                // 尝试通过反射获取Damage属性
                var damageProperty = damageHandler.GetType().GetProperty("Damage");
                if (damageProperty != null)
                {
                    return (float)damageProperty.GetValue(damageHandler);
                }

                // 尝试获取Amount属性
                var amountProperty = damageHandler.GetType().GetProperty("Amount");
                if (amountProperty != null)
                {
                    return (float)amountProperty.GetValue(damageHandler);
                }

                // 如果都获取不到，返回默认值
                return 1.0f;
            }
            catch
            {
                return 1.0f;
            }
        }

        // 清理玩家伤害历史
        private void CleanupPlayerDamageHistory(int playerId)
        {
            if (playerDamageHistory.ContainsKey(playerId))
            {
                playerDamageHistory.Remove(playerId);
            }
            if (lastScp207DamageTime.ContainsKey(playerId))
            {
                lastScp207DamageTime.Remove(playerId);
            }
            if (scp207DamageCount.ContainsKey(playerId))
            {
                scp207DamageCount.Remove(playerId);
            }
        }

        // 获取SCP-207检测统计信息
        private string GetScp207DetectionStats()
        {
            var totalInterceptions = scp207DamageCount.Values.Sum();
            var activePlayers = playerDamageHistory.Count;
            
            return $"SCP-207检测统计: 总拦截次数={totalInterceptions}, 活跃玩家={activePlayers}, " +
                   $"检测阈值={scp207DetectionThreshold:F2}";
        }

        private float GetEstimatedDamage(PlayerHurtingEventArgs ev)
        {
            // LabApi 未在 XML 中暴露统一的伤害 Amount，这里无法精准读取。
            // 作为保守实现，返回一个较大的默认值以触发逻辑，或尝试通过常见类型反射。
            // 为避免反射复杂度，这里按未知时返回 999，使">=10" 分支生效。
            return 999f;
        }

        private void SetEventCanceled(PlayerHurtingEventArgs ev)
        {
            // 事件是否可取消未在文档明确暴露，这里尝试通过 IsAllowed 语义：
            // 若存在属性则置 false；若无则无法直接取消（留空）。
            try
            {
                var prop = ev.GetType().GetProperty("IsAllowed");
                if (prop != null && prop.CanWrite)
                {
                    prop.SetValue(ev, false, null);
                }
            }
            catch { }
        }

        private bool IsHoldingAssaultRifle(Player player)
        {
            try
            {
                var item = player?.CurrentItem;
                if (item == null) return false;
                return item.Type == ItemType.GunE11SR;
            }
            catch { return false; }
        }

        private bool IsHoldingRevolver(Player player)
        {
            try
            {
                var item = player?.CurrentItem;
                if (item == null) return false;
                return item.Type == ItemType.GunRevolver;
            }
            catch { return false; }
        }

        private bool IsHoldingJailbird(Player player)
        {
            try
            {
                var item = player?.CurrentItem;
                if (item == null) return false;

                // 检查多种可能的囚鸟物品类型
                return item.Type == ItemType.Jailbird ||
                       item.Type == (ItemType)50 ||
                       item.Type == ItemType.SCP018; // SCP018作为囚鸟的替代品
            }
            catch { return false; }
        }

        private bool IsHoldingWeapon(Player player)
        {
            try
            {
                var item = player?.CurrentItem;
                if (item == null) return false;

                return IsWeapon(item.Type);
            }
            catch { return false; }
        }

        private bool HasWeaponInInventory(Player player)
        {
            try
            {
                if (player == null) return false;

                // 检查当前手持物品
                if (IsHoldingWeapon(player))
                    return true;

                // 检查背包中的物品（使用反射获取物品列表）
                try
                {
                    var inventory = player.Inventory;
                    if (inventory != null)
                    {
                        // 尝试通过反射获取Items属性
                        var itemsProperty = inventory.GetType().GetProperty("Items");
                        if (itemsProperty != null)
                        {
                            var items = itemsProperty.GetValue(inventory) as System.Collections.IEnumerable;
                            if (items != null)
                            {
                                foreach (var item in items)
                                {
                                    if (item != null)
                                    {
                                        var typeProperty = item.GetType().GetProperty("Type");
                                        if (typeProperty != null && typeProperty.GetValue(item) is ItemType itemType)
                                        {
                                            if (IsWeapon(itemType))
                                                return true;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }

                return false;
            }
            catch { return false; }
        }

        private void ApplySlowEffect(Player target, float durationSeconds)
        {
            if (target == null) return;

            // 尝试通过名称获取常见的"减速"相关效果并启用
            // 优先尝试 Sinkhole（常用的减速效果名称），若不存在则尝试 HeavyFooted 作为替代（近似降低机动性）。
            if (target.TryGetEffect("Sinkhole", out var sinkhole))
            {
                target.EnableEffect(sinkhole, 1, durationSeconds, true);
                return;
            }

            // 回退方案：HeavyFooted（并非严格减速，但会影响机动表现）
            if (target.TryGetEffect("HeavyFooted", out var heavy))
            {
                target.EnableEffect(heavy, 1, durationSeconds, true);
                return;
            }
        }

        // SCP-CN-X专用减速效果方法
        private void ApplyCnxSlowEffect(Player target, float durationSeconds)
        {
            if (target == null) return;

            try
            {
                // 使用Sinkhole效果进行减速
                if (target.TryGetEffect("Sinkhole", out var sinkhole))
                {
                    target.EnableEffect(sinkhole, 1, durationSeconds, true);
                }
                else
                {
                    // 备用方案：使用HeavyFooted效果
                    if (target.TryGetEffect("HeavyFooted", out var heavy))
                    {
                        target.EnableEffect(heavy, 1, durationSeconds, true);
                    }
                }
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }

        private void OnCommandExecuting(CommandExecutingEventArgs ev)
        {
            // 处理玩家聊天命令：.bc 和 .c
            if (ev.CommandType == LabApi.Features.Enums.CommandType.Client)
            {
                var command = ev.CommandName ?? string.Empty;
                var commandArgs = ev.Arguments.ToArray();

                // 检查是否是玩家聊天命令
                if (command.Equals("bc", StringComparison.OrdinalIgnoreCase) ||
                    command.Equals("c", StringComparison.OrdinalIgnoreCase))
                {
                    ev.IsAllowed = false; // 阻止默认处理

                    // 处理 .bc 命令：全局广播
                    if (command.Equals("bc", StringComparison.OrdinalIgnoreCase))
                    {
                        if (commandArgs.Length == 0)
                        {
                            var senderPlayer = Player.Get(ev.Sender.SenderId);
                            senderPlayer?.SendConsoleMessage("用法：.bc [消息]", "white");
                return;
                        }

                        // 检查使用次数限制
                        if (!bcUsageCount.ContainsKey(ev.Sender.SenderId))
                            bcUsageCount[ev.Sender.SenderId] = 0;

                        if (bcUsageCount[ev.Sender.SenderId] >= 3)
                        {
                            var senderPlayer = Player.Get(ev.Sender.SenderId);
                            senderPlayer?.SendConsoleMessage("本局已使用3次全局广播", "red");
                            return;
                        }

                        // 增加使用次数
                        bcUsageCount[ev.Sender.SenderId]++;

                        // 构建消息
                        var message = string.Join(" ", commandArgs);
                        var broadcastMessage = $"【Global】{ev.Sender.Nickname}:{message}";

                        // 向所有玩家发送广播
                        foreach (var player in Player.List)
                        {
                            if (player != null)
                            {
                                player.SendBroadcast(broadcastMessage, 5);
                            }
                        }

                        var senderPlayer2 = Player.Get(ev.Sender.SenderId);
                        senderPlayer2?.SendConsoleMessage($"全局广播已发送 (剩余次数: {3 - bcUsageCount[ev.Sender.SenderId]})", "green");
                        return;
                    }

                    // 处理 .c 命令：同阵营聊天
                    if (command.Equals("c", StringComparison.OrdinalIgnoreCase))
                    {
                        if (commandArgs.Length == 0)
                        {
                            var senderPlayerForUsage = Player.Get(ev.Sender.SenderId);
                            senderPlayerForUsage?.SendConsoleMessage("用法：.c [消息]", "white");
                            return;
                        }

                        // 构建消息
                        var message = string.Join(" ", commandArgs);
                        var teamMessage = $"【队伍聊天】{ev.Sender.Nickname}:{message}";

                        // 获取发送者的阵营 - 需要通过Player对象获取Role
                        var senderPlayerForC = Player.Get(ev.Sender.SenderId);
                        if (senderPlayerForC == null)
                        {
                            // 无法获取玩家信息，静默处理
                            return;
                        }

                        var senderRole = senderPlayerForC.Role;
                        var senderTeam = GetPlayerTeam(senderRole);

                        // 向同阵营玩家发送消息（包括发送者自己）
                        foreach (var player in Player.List)
                        {
                            if (player != null)
                            {
                                var playerTeam = GetPlayerTeam(player.Role);
                                if (playerTeam == senderTeam)
                                {
                                    player.SendBroadcast(teamMessage, 5);
                                }
                            }
                        }

                        senderPlayerForC.SendConsoleMessage("队伍消息已发送", "green");
                        return;
                    }
                }
            }

            // 处理 RA 命令
            if (ev.CommandType == LabApi.Features.Enums.CommandType.RemoteAdmin)
            {
            var name = ev.CommandName ?? string.Empty;
            var args = ev.Arguments.ToArray();

            // 使用 CommandName 解析命令
            if (name.Equals("zy", System.StringComparison.OrdinalIgnoreCase))
            {
                // 拦截该命令，后续不再交给默认处理
                ev.IsAllowed = false;

                if (args.Length >= 2 && args[0].Equals("set", System.StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(args[1], out var playerId))
                    {
                        var target = Player.Get(playerId);
                        if (target != null)
                        {
                            AssignZhuYi(target);
                        }
                    }
                }
            }


            // 处理 RA 命令：cnx set [玩家编号]
            if (name.Equals("cnx", StringComparison.OrdinalIgnoreCase))
            {
                ev.IsAllowed = false;
                if (args.Length >= 2 && args[0].Equals("set", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(args[1], out var playerId))
                    {
                        var target = Player.Get(playerId);
                        if (target != null)
                        {
                                // 管理员手动生成时，先处死再变角色
                                target.Kill("您的身份被管理员主动修改，这并不是自动刷新，若您认为涉及乱权请及时截屏举报");

                                // 延迟执行角色转换
                                Timing.CallDelayed(1f, () =>
                                {
                                    try
                                    {
                                        AssignCnx(target);
                                    }
                                    catch (System.Exception ex)
                                    {
                                    }
                                });
                            }
                        }
                    }
                }
 
            // 处理 RA 命令：520 set [玩家编号]
            if (name.Equals("520", StringComparison.OrdinalIgnoreCase))
            {
                ev.IsAllowed = false;
                if (args.Length >= 2 && args[0].Equals("set", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(args[1], out var playerId))
                    {
                        var target = Player.Get(playerId);
                        if (target != null)
                        {
                            // 管理员手动生成时，先处死再变角色
                            target.Kill("您的身份被管理员主动修改，这并不是自动刷新，若您认为涉及乱权请及时截屏举报");

                            // 延迟执行角色转换
                            Timing.CallDelayed(1f, () =>
                            {
                                try
                                {
                                    // 先设置为D级人员
                                    target.Role = RoleTypeId.ClassD;
                                    
                                    // 再延迟0.1秒后给角色功能
                                    Timing.CallDelayed(0.1f, () =>
                                    {
                                        try
                                        {
                                            SetPlayerAsScp520(target);
                                        }
                                        catch (System.Exception ex)
                                        {
                                            LabApi.Features.Console.Logger.Error($"[SCP-520] 角色功能分配失败: {ex.Message}");
                                        }
                                    });
                                }
                                catch (System.Exception ex)
                                {
                                    LabApi.Features.Console.Logger.Error($"[SCP-520] D级人员设置失败: {ex.Message}");
                                }
                            });
                        }
                    }
                }
            }

            // 处理 RA 命令：dragon set [玩家编号]
            if (name.Equals("dragon", StringComparison.OrdinalIgnoreCase))
            {
                ev.IsAllowed = false;
                if (args.Length >= 2 && args[0].Equals("set", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(args[1], out var playerId))
                    {
                        var target = Player.Get(playerId);
                        if (target != null)
                        {
                            // 管理员手动生成时，先处死再变角色
                            target.Kill("您的身份被管理员主动修改，这并不是自动刷新，若您认为涉及乱权请及时截屏举报");

                            // 延迟执行角色转换
                            Timing.CallDelayed(1f, () =>
                            {
                                try
                                {
                                    // 先设置为D级人员
                                    target.Role = RoleTypeId.ClassD;
                                    
                                    // 再延迟0.1秒后给角色功能
                                    Timing.CallDelayed(0.1f, () =>
                                    {
                                        try
                                        {
                                            AssignDragonMaster(target);
                                        }
                                        catch (System.Exception ex)
                                        {
                                            LabApi.Features.Console.Logger.Error($"[驯龙高手] 角色功能分配失败: {ex.Message}");
                                        }
                                    });
                                }
                                catch (System.Exception ex)
                                {
                                    LabApi.Features.Console.Logger.Error($"[驯龙高手] D级人员设置失败: {ex.Message}");
                                }
                            });
                        }
                    }
                }
            }

            // 处理 RA 命令：dragon2 set [玩家编号]
            if (name.Equals("dragon2", StringComparison.OrdinalIgnoreCase))
            {
                ev.IsAllowed = false;
                if (args.Length >= 2 && args[0].Equals("set", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(args[1], out var playerId))
                    {
                        var target = Player.Get(playerId);
                        if (target != null)
                        {
                            // 管理员手动生成时，先处死再变角色
                            target.Kill("您的身份被管理员主动修改，这并不是自动刷新，若您认为涉及乱权请及时截屏举报");

                            // 延迟执行角色转换
                            Timing.CallDelayed(1f, () =>
                            {
                                try
                                {
                                    // 先设置为教程角色
                                    target.Role = RoleTypeId.Tutorial;
                                    
                                    // 再延迟0.1秒后给角色功能
                                    Timing.CallDelayed(0.1f, () =>
                                    {
                                        try
                                        {
                                            AssignToothless(target);
                                        }
                                        catch (System.Exception ex)
                                        {
                                            LabApi.Features.Console.Logger.Error($"[无牙仔] 角色功能分配失败: {ex.Message}");
                                        }
                                    });
                                }
                                catch (System.Exception ex)
                                {
                                    LabApi.Features.Console.Logger.Error($"[无牙仔] 教程角色设置失败: {ex.Message}");
                                }
                            });
                        }
                    }
                }
            }

                // 处理 RA 命令：HB 1 - 刷新含有海豹突击队的CI
                if (name.Equals("hb", StringComparison.OrdinalIgnoreCase))
                {
                    ev.IsAllowed = false;

                    // HB set [玩家编号] 1/2 - 设置指定玩家为海豹突击队
                    if (args.Length >= 3 && args[0].Equals("set", StringComparison.OrdinalIgnoreCase))
                    {
                        if (int.TryParse(args[1], out var playerId))
                        {
                            var target = Player.Get(playerId);
                            if (target != null)
                            {
                                try
                                {
                                    // 先处死玩家
                                    target.Kill("管理员强制设置为海豹突击队");

                                    // 延迟转换，确保处死完成
                                    MEC.Timing.CallDelayed(2f, () =>
                                    {
                                        try
                                        {
                                            if (target != null)
                                            {
                                                if (args[2].Equals("1", StringComparison.OrdinalIgnoreCase))
                                                {
                                                    // 设置为队长
                                                    AssignSealTeamLeader(target);
                                                }
                                                else if (args[2].Equals("2", StringComparison.OrdinalIgnoreCase))
                                                {
                                                    // 设置为队员
                                                    AssignSealTeamMember(target);
                                                }
                                                else
                                                {
                                                }
                                            }
                                        }
                                        catch (System.Exception ex)
                                        {
                                        }
                                    });
                                }
                                catch (System.Exception ex)
                                {
                                }
                            }
                            else
                            {
                            }
                        }
                        else
                        {
                        }
                    }
                    else
                    {
                    }
                }

                // 处理 RA 命令：181 set [玩家编号]
                if (name.Equals("181", StringComparison.OrdinalIgnoreCase))
                {
                    ev.IsAllowed = false;
                    if (args.Length >= 2 && args[0].Equals("set", StringComparison.OrdinalIgnoreCase))
                    {
                        if (int.TryParse(args[1], out var playerId))
                        {
                            var target = Player.Get(playerId);
                            if (target != null)
                            {
                                // 管理员手动生成时，先处死再变角色
                                target.Kill("您的身份被管理员主动修改，这并不是自动刷新，若您认为涉及乱权请及时截屏举报");

                                // 延迟执行角色转换
                                Timing.CallDelayed(1f, () =>
                                {
                                    try
                                    {
                                        AssignScp181(target);
                                    }
                                    catch (System.Exception ex)
                                    {
                                    }
                                });
                            }
                        }
                    }
                }

                // 处理 RA 命令：999 set [玩家编号]
                if (name.Equals("999", StringComparison.OrdinalIgnoreCase))
                {
                    ev.IsAllowed = false;
                    if (args.Length >= 2 && args[0].Equals("set", StringComparison.OrdinalIgnoreCase))
                    {
                        if (int.TryParse(args[1], out var playerId))
                        {
                            var target = Player.Get(playerId);
                            if (target != null)
                            {
                                // 管理员手动生成时，先处死再变角色
                                target.Kill("您的身份被管理员主动修改，这并不是自动刷新，若您认为涉及乱权请及时截屏举报");

                                // 延迟执行角色转换
                                Timing.CallDelayed(1f, () =>
                                {
                                    try
                                    {
                                        AssignScp999(target);
                                    }
                                    catch (System.Exception ex)
                                    {
                                    }
                                });
                            }
                        }
                    }
                }

                // 处理 RA 命令：yl set [玩家编号] - 友利奈绪
                if (name.Equals("yl", StringComparison.OrdinalIgnoreCase))
                {
                    ev.IsAllowed = false;
                    if (args.Length >= 2 && args[0].Equals("set", StringComparison.OrdinalIgnoreCase))
                    {
                        if (int.TryParse(args[1], out var playerId))
                        {
                            var target = Player.Get(playerId);
                            if (target != null)
                            {
                                // 管理员手动生成时，先处死再变角色
                                target.Kill("您的身份被管理员主动修改，这并不是自动刷新，若您认为涉及乱权请及时截屏举报");

                                // 延迟执行角色转换
                                Timing.CallDelayed(1f, () =>
                                {
                                    try
                                    {
                                        // 使用反射调用ExiledPlugin中的友利奈绪分配方法
                                        var exiledPluginType = System.Type.GetType("ClassLibrary6.ExiledPlugin, ClassLibrary6");
                                        if (exiledPluginType != null)
                                        {
                                            var instanceProperty = exiledPluginType.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                                            if (instanceProperty != null)
                                            {
                                                var instance = instanceProperty.GetValue(null);
                                                if (instance != null)
                                                {
                                                    var assignMethod = exiledPluginType.GetMethod("AssignYuriNao", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                                    if (assignMethod != null)
                                                    {
                                                        var exiledPlayer = Exiled.API.Features.Player.Get(target.ReferenceHub);
                                                        assignMethod.Invoke(instance, new object[] { exiledPlayer });
                                                    }
                                                }
                                            }
                                        }
                                    }
                                    catch (System.Exception ex)
                                    {
                                    }
                                });
                            }
                        }
                    }
                }

                // 处理 RA 命令：076 set [玩家编号]
                if (name.Equals("076", StringComparison.OrdinalIgnoreCase))
                {
                    ev.IsAllowed = false;
                    if (args.Length >= 2 && args[0].Equals("set", StringComparison.OrdinalIgnoreCase))
                    {
                        if (int.TryParse(args[1], out var playerId))
                        {
                            var target = Player.Get(playerId);
                            if (target != null)
                            {
                                // 管理员手动生成时，先处死再变角色
                                target.Kill("您的身份被管理员主动修改，这并不是自动刷新，若您认为涉及乱权请及时截屏举报");

                                // 延迟执行角色转换
                                Timing.CallDelayed(1f, () =>
                                {
                                    try
                                    {
                                        AssignScp076(target);
                                    }
                                    catch (System.Exception ex)
                                    {
                                    }
                                });
                            }
                        }
                    }
                }

                // 处理 RA 命令：MTF 1 - 立即刷新九尾狐
                if (name.Equals("MTF", StringComparison.OrdinalIgnoreCase))
                {
                    ev.IsAllowed = false;
                    if (args.Length >= 1 && args[0].Equals("1", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            // 触发九尾狐刷新
                            var success = TriggerMtfSpawn();
                            if (success)
                            {
                            }
                            else
                            {
                            }
                        }
                        catch (System.Exception ex)
                        {
                        }
                    }
                }

                // 处理 RA 命令：CT 1 - 立即刷新混沌分裂者
                if (name.Equals("CT", StringComparison.OrdinalIgnoreCase))
                {
                    ev.IsAllowed = false;
                    if (args.Length >= 1 && args[0].Equals("1", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            // 触发混沌分裂者刷新
                            var success = TriggerChaosSpawn();
                            if (success)
                            {
                            }
                            else
                            {
                            }
                        }
                        catch (System.Exception ex)
                        {
                        }
                    }
                }

                // 处理 RA 命令：wg give [玩家编号]
                if (name.Equals("wg", StringComparison.OrdinalIgnoreCase))
                {
                    ev.IsAllowed = false;
                    if (args.Length >= 2 && args[0].Equals("give", StringComparison.OrdinalIgnoreCase))
                    {
                        if (int.TryParse(args[1], out var playerId))
                        {
                            var target = Player.Get(playerId);
                            if (target != null)
                            {
                                GiveViagraToPlayer(target);
                            }
                            else
                            {
                            }
                        }
                        else
                        {
                        }
                    }
                }
            }
        }

        // -------------------- SCP-CN-X  --------------------
        private readonly HashSet<int> cnxPlayerIds = new HashSet<int>();

        // -------------------- 等级系统  --------------------
        private Dictionary<string, PlayerLevelData> playerLevelData = new Dictionary<string, PlayerLevelData>();
        private string levelDataFilePath = Path.Combine(@"C:\Users\Administrator\AppData\Roaming\SCP Secret Laboratory", "player_level_data.txt");
        
        // -------------------- VIP系统  --------------------
        private Dictionary<string, bool> vipPlayers = new Dictionary<string, bool>(); // UserId -> IsVip
        private string vipDataFilePath = Path.Combine(@"C:\Users\Administrator\AppData\Roaming\SCP Secret Laboratory", "vip_players.txt");
        
        // 常亮显示系统
        private Dictionary<string, CoroutineHandle> playerDisplayCoroutines = new Dictionary<string, CoroutineHandle>();
        private Dictionary<string, PlayerDisplay> playerDisplays = new Dictionary<string, PlayerDisplay>();
        private Dictionary<string, Hint> playerHints = new Dictionary<string, Hint>();
        private Dictionary<string, Player> lastSpectatedPlayers = new Dictionary<string, Player>();
        
        // 队友数量显示系统
        private Dictionary<string, CoroutineHandle> teammateCountCoroutines = new Dictionary<string, CoroutineHandle>();
        private Dictionary<string, Hint> teammateCountHints = new Dictionary<string, Hint>();
        
        // SCP-914状态显示系统(HMS)
        private Dictionary<int, Hint> scp914Hints = new Dictionary<int, Hint>(); // 玩家ID -> SCP-914状态Hint

        // -------------------- SCP-181  --------------------
        private readonly HashSet<int> scp181PlayerIds = new HashSet<int>();
        
        // -------------------- SCP-076-2  --------------------
        private readonly HashSet<int> scp0762PlayerIds = new HashSet<int>();
        
        // -------------------- 海豹突击队  --------------------
        private readonly HashSet<int> sealPlayerIds = new HashSet<int>();
        private readonly HashSet<int> sealLeaderPlayerIds = new HashSet<int>();
        
        // -------------------- 超大物品系统 - 简化版本  --------------------
        private Dictionary<int, int> giantScp500PickupCount = new Dictionary<int, int>(); // 玩家ID -> SCP-500拾取次数
        private Dictionary<int, int> giantScp1853PickupCount = new Dictionary<int, int>(); // 玩家ID -> 拾取次数
        private HashSet<int> viagraUsers = new HashSet<int>(); // 使用过伟哥的玩家
        private HashSet<ushort> groundViagraSerials = new HashSet<ushort>(); // 地上伟哥的序列号
        private HashSet<int> viagraHintPlayers = new HashSet<int>(); // 正在显示伟哥提示的玩家
        private bool viagraHintCoroutineRunning = false; // 伟哥提示协程运行状态
        
        // SCP治疗系统相关
        private bool scpHealCoroutineRunning = false; // SCP治疗协程运行状态
        
        // SCP-CN-X回血系统
        private bool cnxHealCoroutineRunning = false; // SCP-CN-X回血协程运行状态
        private Dictionary<int, Vector3> cnxLastPositions = new Dictionary<int, Vector3>(); // 记录SCP-CN-X上次位置
        
        // 聊天系统
        private Dictionary<string, int> bcUsageCount = new Dictionary<string, int>(); // 玩家ID -> 本局使用.bc次数
        
        // 海豹突击队系统
        private HashSet<int> sealTeamMemberIds = new HashSet<int>(); // 海豹突击队队员ID
        private HashSet<int> sealTeamLeaderIds = new HashSet<int>(); // 海豹突击队队长ID
        private bool sealTeamHealCoroutineRunning = false; // 海豹突击队治疗协程运行状态
        
        // SCP-999系统
        private HashSet<int> scp999PlayerIds = new HashSet<int>(); // SCP-999玩家ID
        
        // 跟踪刚复活的CI玩家
        private List<int> recentlyRevivedCiPlayers = new List<int>();
        private bool isSealTeamSpawnInProgress = false;
        
        // 超大物品位置记录
        private Vector3 giantScp500Position1 = Vector3.zero; // GATEA位置 - SCP-500
        private Vector3 giantScp500Position2 = Vector3.zero; // GATEB位置 - SCP-500
        private Vector3 giantScp1853Position = Vector3.zero; // 检查点位置

        // -------------------- SCP-076-2  --------------------
        private readonly HashSet<int> scp076PlayerIds = new HashSet<int>();
        private readonly HashSet<int> scp076SpawnedThisRound = new HashSet<int>(); // 本回合已生成过SCP-076的玩家

        // -------------------- 入服欢迎插件  --------------------
        private bool isWelcomeBroadcastActive = false; // 当前是否有欢迎broadcast在显示
        private bool isPreRoundWelcomeHintActive = false; // 当前是否有游戏开始前的欢迎hint在显示
        private System.Collections.Generic.List<Player> preRoundWelcomePlayers = new System.Collections.Generic.List<Player>(); // 游戏开始前需要显示欢迎hint的玩家

        // 开始游戏开始前的持续欢迎hint
        private void StartPreRoundWelcomeHint()
        {
            if (isPreRoundWelcomeHintActive) return;
            
            isPreRoundWelcomeHintActive = true;
            
            // 持续发送欢迎hint
            MEC.Timing.RunCoroutine(PreRoundWelcomeHintCoroutine());
        }

        // 停止游戏开始前的持续欢迎hint
        private void StopPreRoundWelcomeHint()
        {
            isPreRoundWelcomeHintActive = false;
            preRoundWelcomePlayers.Clear();
        }

        // 游戏开始前欢迎hint的协程
        private System.Collections.Generic.IEnumerator<float> PreRoundWelcomeHintCoroutine()
        {
            while (isPreRoundWelcomeHintActive)
            {
                // 向所有在欢迎列表中的玩家发送hint
                foreach (var player in preRoundWelcomePlayers.ToArray())
                {
                    if (player != null)
                    {
                        //player.SendHint(" \n \n \n \n \n \n欢迎来到<color=#00FFFF>咕咕嘎嘎服务器</color>\n服务器q群765339397", 1.1f);
                    }
                }
                
                // 等待1秒后再次发送
                yield return MEC.Timing.WaitForSeconds(1f);
            }
        }

        // -------------------- 随机锁门系统 --------------------
        private readonly List<Door> currentlyLockedDoors = new List<Door>(); // 当前被锁定的门
        private readonly Dictionary<Door, float> doorUnlockTimes = new Dictionary<Door, float>(); // 门的解锁时间

        // -------------------- 特殊医疗包系统 --------------------
        private readonly HashSet<ushort> specialMedicalPackSerials = new HashSet<ushort>(); // 特殊医疗包序列号
        private readonly Dictionary<ushort, Vector3> specialMedicalPackPositions = new Dictionary<ushort, Vector3>(); // 特殊医疗包位置

        // -------------------- 驯龙高手系统 --------------------
        private readonly HashSet<int> dragonMasterPlayerIds = new HashSet<int>(); // 驯龙高手玩家ID
        private readonly HashSet<int> toothlessPlayerIds = new HashSet<int>(); // 无牙仔玩家ID
        private readonly Dictionary<int, float> dragonMasterCooldowns = new Dictionary<int, float>(); // 驯龙高手技能冷却时间

        // 在轻收容厕所生成18个2倍大小医疗包
        private void SpawnSpecialMedicalPacks()
        {
            try
            {
                // 获取轻收容区的所有房间
                var lczRooms = Room.Get(FacilityZone.LightContainment);
                if (lczRooms == null) return;

                // 获取所有轻收容房间（排除无效房间）
                var availableRooms = lczRooms.Where(r => r != null && r.Position != Vector3.zero).ToList();
                if (availableRooms.Count == 0)
                {
                    LabApi.Features.Console.Logger.Warn("[特殊医疗包] 找不到轻收容房间，跳过生成");
                    return;
                }

                var random = new System.Random();
                var spawnedCount = 0;

                // 生成18个特殊医疗包，分布在随机房间的正中央
                for (int i = 0; i < 18; i++)
                {
                    // 随机选择一个房间
                    var selectedRoom = availableRooms[random.Next(availableRooms.Count)];
                    var roomPosition = selectedRoom.Position;
                    
                    // 在房间正中央生成（房间位置就是房间中心）
                    var position = new Vector3(roomPosition.x, roomPosition.y + 1f, roomPosition.z);

                    // 创建2倍大小的医疗包
                    var giantScale = new Vector3(2f, 2f, 2f);
                    var pickup = Pickup.Create(ItemType.Medkit, position, Quaternion.identity, giantScale);
                    
                    if (pickup != null)
                    {
                        pickup.Spawn();
                        
                        // 记录序列号和位置
                        specialMedicalPackSerials.Add(pickup.Serial);
                        specialMedicalPackPositions[pickup.Serial] = position;
                        spawnedCount++;
                    }
                }

                LabApi.Features.Console.Logger.Info($"[特殊医疗包] 已在轻收容随机房间生成{spawnedCount}个特殊医疗包");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[特殊医疗包] 生成失败: {ex.Message}");
            }
        }

        private bool IsCnx(Player player)
        {
            return player != null && cnxPlayerIds.Contains(player.PlayerId);
        }

        private bool IsYuriNao(Player player)
        {
            if (player == null) return false;
            
            try
            {
                // 通过血量上限检测友利奈绪（250HP）
                if (player.IsAlive && player.MaxHealth == 250f && player.Role == RoleTypeId.Tutorial)
                {
                    return true;
                }
                
                return false;
            }
            catch (System.Exception ex)
            {
                return false;
            }
        }

        private bool IsScp181(Player player)
        {
            return player != null && scp181PlayerIds.Contains(player.PlayerId);
        }

        private bool IsScp076(Player player)
        {
            return player != null && scp076PlayerIds.Contains(player.PlayerId);
        }

        private bool IsScp999(Player player)
        {
            return player != null && scp999PlayerIds.Contains(player.PlayerId);
        }

        private bool IsDragonMaster(Player player)
        {
            return player != null && dragonMasterPlayerIds.Contains(player.PlayerId);
        }

        private bool IsToothless(Player player)
        {
            return player != null && toothlessPlayerIds.Contains(player.PlayerId);
        }


        // -------------------- SCP-914状态提示系统 --------------------
        
        private void StartScp914StatusDetection()
            {
            // 停止旧的协程（如果存在）
            Timing.KillCoroutines("Scp914StatusDetection");
            // 启动新的协程
            Timing.RunCoroutine(Scp914StatusDetectionCoroutine(), "Scp914StatusDetection");
        }

        private IEnumerator<float> Scp914StatusDetectionCoroutine()
        {
            while (true)
            {
                try
                {
                    CheckScp914StatusForAllPlayers();
            }
            catch (System.Exception ex)
            {
                    // 静默处理异常
                }

                yield return Timing.WaitForSeconds(0.1f); // 每0.1秒检查一次
            }
        }
        
        private void CheckScp914StatusForAllPlayers()
        {
            try
            {
                foreach (var player in Player.List)
                {
                    if (player == null || !player.IsAlive) continue;
                    
                    bool isInScp914Area = IsPlayerInScp914Area(player);
                    bool wasInArea = playersInScp914Area.Contains(player.PlayerId);
                    
                    if (isInScp914Area && !wasInArea)
                    {
                        // 玩家进入SCP-914区域
                        playersInScp914Area.Add(player.PlayerId);
                        ShowScp914StatusHint(player);
                    }
                    else if (!isInScp914Area && wasInArea)
                    {
                        // 玩家离开SCP-914区域
                        playersInScp914Area.Remove(player.PlayerId);
                        
                        // 移除914 hint
                        if (scp914Hints.ContainsKey(player.PlayerId))
                        {
                            var hint = scp914Hints[player.PlayerId];
                            if (hint != null)
                            {
                                var playerDisplay = PlayerDisplay.Get(player);
                                if (playerDisplay != null)
                                {
                                    playerDisplay.RemoveHint(hint);
                                }
                            }
                            scp914Hints.Remove(player.PlayerId);
                        }
                    }
                    else if (isInScp914Area && wasInArea)
                    {
                        // 玩家仍在SCP-914区域，更新状态显示
                        ShowScp914StatusHint(player);
                    }
                }
            }
            catch (System.Exception ex)
            {
            }
        }
        
        private bool IsPlayerInScp914Area(Player player)
        {
            try
            {
                if (player == null || !player.IsAlive) return false;
                
                var scp914 = LabApi.Features.Wrappers.Scp914.Instance;
                if (scp914 == null) return false;
                
                var playerPosition = player.Position;
                
                // 使用SCP-914的Transform来获取准确位置
                var intakeTransform = LabApi.Features.Wrappers.Scp914.IntakeChamberTransform;
                var outputTransform = LabApi.Features.Wrappers.Scp914.OutputChamberTransform;
                
                if (intakeTransform != null && outputTransform != null)
                {
                    var intakePos = intakeTransform.position;
                    var outputPos = outputTransform.position;
                    
                    // 计算两个房间的中心点
                    var centerPos = (intakePos + outputPos) / 2f;
                    
                    // 计算距离，如果玩家在20米范围内则认为在914区域
                    var distance = Vector3.Distance(playerPosition, centerPos);
                    return distance <= 20f;
                }
                
                return false;
            }
            catch
            {
                return false;
            }
        }
        
        private void ShowScp914StatusHint(Player player)
        {
            try
            {
                var scp914 = LabApi.Features.Wrappers.Scp914.Instance;
                if (scp914 == null)
                {
                    return;
                }
                
                string statusText = GetScp914StatusText(LabApi.Features.Wrappers.Scp914.KnobSetting);
                string hintText = $"<color=#00FFFF><size=30>SCP-914当前状态：{statusText}</size></color>";
                
                // 使用HintServiceMeow系统
                var playerDisplay = PlayerDisplay.Get(player);
                if (playerDisplay != null)
                {
                    // 如果已存在hint,更新文本
                    if (scp914Hints.ContainsKey(player.PlayerId))
                    {
                        var existingHint = scp914Hints[player.PlayerId];
                        if (existingHint != null)
                        {
                            existingHint.Text = hintText;
                        }
                    }
                    else
                    {
                        // 创建新的hint,放在屏幕最上方
                        var hint = new Hint
                        {
                            Text = hintText,
                            FontSize = 25,
                            YCoordinate = 50, // 屏幕最上方
                            Alignment = HintAlignment.Center
                        };
                        
                        playerDisplay.AddHint(hint);
                        scp914Hints[player.PlayerId] = hint;
                    }
                }
            }
            catch (System.Exception ex)
            {
            }
        }
        
        private string GetScp914StatusText(object knobSetting)
        {
            try
            {
                if (knobSetting == null) return "未知";
                
                // 直接使用枚举的ToString()方法
                string settingName = knobSetting.ToString();
                
                // 根据枚举值转换为中文
                switch (settingName)
                {
                    case "Rough":
                        return "超粗加工";
                    case "Coarse":
                        return "粗加工";
                    case "OneToOne":
                        return "1:1";
                    case "Fine":
                        return "精加工";
                    case "VeryFine":
                        return "超精加工";
                    default:
                        return settingName;
                }
            }
            catch
            {
                return "未知";
            }
        }


        private bool HasAliveScp076()
            {
                try
                {
                // 获取所有玩家
                    var listProp = typeof(Player).GetProperty("List");
                if (listProp == null) return false;
                        var all = listProp.GetValue(null) as System.Collections.IEnumerable;
                
                foreach (var obj in all)
                {
                    var player = obj as Player;
                    if (player == null) continue;
                    
                    // 检查是否是存活的SCP-076-2
                    if (IsScp076(player) && player.IsAlive)
                    {
                        return true;
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
        }


        private void AssignCnx(Player player)
        {
            if (player == null) return;

            // 如果"谁是内鬼"模式开启，阻止插件角色分配
            if (IsSSNGModeEnabled())
            {
                LabApi.Features.Console.Logger.Info($"[WelcomePlugin] 谁是内鬼模式已开启，阻止SCP-CN-X角色分配: {player.Nickname}");
                return;
            }

            try
            {
                // 保存当前位置
                var currentPosition = player.Position;
                
                // 设置为教程角色，但保持SCP阵营属性
            player.SetRole(RoleTypeId.Tutorial, RoleChangeReason.Respawn, RoleSpawnFlags.All);

                // 使用主线程安全的延迟应用属性
                Timing.CallDelayed(0.1f, () =>
                {
                    try
                    {
                        // 手动设置SCP阵营属性，因为教程角色默认不是SCP阵营
                        // 通过反射设置角色的Faction属性
                        try
                        {
                            var roleBase = player.Role;
                            if (roleBase != null)
                            {
                                var factionField = roleBase.GetType().GetField("_faction", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                                if (factionField != null)
                                {
                                    // 设置为SCP阵营 (PlayerRoles.Faction.Scp)
                                    factionField.SetValue(roleBase, 1); // SCP阵营的值通常是1
                                }
                            }
                        }
                        catch (System.Exception ex)
                        {
                        }

            cnxPlayerIds.Add(player.PlayerId);

            TryClearInventory(player);
            player.AddItem(ItemType.Flashlight, InventorySystem.Items.ItemAddReason.AdminCommand);
            player.AddItem(ItemType.GunRevolver, InventorySystem.Items.ItemAddReason.AdminCommand);
            player.AddItem(ItemType.SCP018, InventorySystem.Items.ItemAddReason.AdminCommand);
            player.AddItem(ItemType.KeycardMTFCaptain, InventorySystem.Items.ItemAddReason.AdminCommand);
         
            player.AddAmmo(ItemType.Ammo44cal, 60);

                        // 设置血量200
            player.MaxHealth = 200f;
            player.Health = 200f;

                        // 添加Movement Boost效果（移速提升x10）
                        if (player.TryGetEffect("MovementBoost", out var movementBoostEffect))
                        {
                            player.EnableEffect(movementBoostEffect, 10, 999999f, true);
                        }

                        // 传送至SCP-173房间
                        TeleportToScp173Room(player);

                        // 设置SCP-CN-X称号
                        SetCnxBadge(player);

                        // 开局提示：你是SCP-CN-X，拥有极强的伤害减免，帮助SCP阵营取得胜利
                        player.SendHint("\n \n \n \n \n \n \n \n \n \n \n \n \n \n <size=25>你是<color=#00FFFF>SCP-CN-X</color>，拥有极强的伤害减免，使用左轮击中敌人造成高额伤害和减速效果，不可捡起任何物品\n站立不动可恢复血量，帮助<color=red>SCP阵营</color>取得胜利！</size>", 250f);
                        
                        // 初始化位置追踪
                        cnxLastPositions[player.PlayerId] = player.Position;
                    }
                    catch (System.Exception ex)
                    {
                    }
                });
            }
            catch (System.Exception ex)
            {
            }
        }

        private void TeleportToScp173Room(Player player)
        {
            if (player == null) return;

            // 传送到HCZ服务器房间
            try
            {
                var hczServerRooms = Room.Get(RoomName.HczServers);
                if (hczServerRooms != null && hczServerRooms.Count() > 0)
                {
                    var hczServerRoom = hczServerRooms.FirstOrDefault();
                    var spawnPosition = hczServerRoom.Position;
                    // 向上传送两格，防止遁地掉虚空
                    spawnPosition.y += 2f;
                    player.Position = spawnPosition;
                    player.SendHint("已传送到HCZ服务器房间", 2f);
                    return;
                }
                
                // 如果找不到HCZ服务器房间，传送到重收容区随机房间
                var hczRooms = Room.Get(FacilityZone.HeavyContainment);
                if (hczRooms != null && hczRooms.Count() > 0)
                {
                    var random = new System.Random();
                    var randomRoom = hczRooms.ElementAt(random.Next(hczRooms.Count()));
                    var spawnPosition = randomRoom.Position;
                    spawnPosition.y += 2f;
                    player.Position = spawnPosition;
                    player.SendHint("已传送到重收容区随机房间", 2f);
                }
            }
            catch (System.Exception ex)
            {
                // 异常处理，传送到随机房间
                var hczRooms = Room.Get(FacilityZone.HeavyContainment);
                if (hczRooms != null && hczRooms.Count() > 0)
                {
                    var random = new System.Random();
                    var randomRoom = hczRooms.ElementAt(random.Next(hczRooms.Count()));
                    var spawnPosition = randomRoom.Position;
                    spawnPosition.y += 2f;
                    player.Position = spawnPosition;
                    player.SendHint("已传送到重收容区随机房间", 2f);
                }
            }
        }

        private void TeleportToScp999SpawnPoint(Player player)
        {
            if (player == null) return;

            // 传送到HCZ SCP049房间
        }

        private void AssignScp181(Player player)
        {
            if (player == null) return;

            // 如果"谁是内鬼"模式开启，阻止插件角色分配
            if (IsSSNGModeEnabled())
            {
                LabApi.Features.Console.Logger.Info($"[WelcomePlugin] 谁是内鬼模式已开启，阻止SCP-181角色分配: {player.Nickname}");
                return;
            }

            try
            {
                // 记录为SCP-181
                scp181PlayerIds.Add(player.PlayerId);
                
                // 设置血量120
                player.MaxHealth = 120f;
                player.Health = 120f;

                // 清理背包并发放物品
            TryClearInventory(player);
            player.AddItem(ItemType.Flashlight, InventorySystem.Items.ItemAddReason.AdminCommand);

                // 设置SCP-181称号
                SetScp181Badge(player);

                // 启动负面效果清理循环（确保SCP-181不受负面效果影响）
                StartScp181NegativeEffectCleanup(player);

                // 开局提示：你是SCP181，你有小概率可无权限卡打开门锁！
                player.SendHint(" \n \n \n \n \n \n \n \n \n \n \n \n \n \n \n <size=25>你是<color=yellow>SCP181，你有小概率可无权限卡打开门锁，捡东西等多种互动可触发幸运事件</color></size>", 40f);
            }
            catch (System.Exception ex)
            {
            }
        }

        private void AssignScp999(Player player)
        {
            if (player == null) return;

            // 如果"谁是内鬼"模式开启，阻止插件角色分配
            if (IsSSNGModeEnabled())
            {
                LabApi.Features.Console.Logger.Info($"[WelcomePlugin] 谁是内鬼模式已开启，阻止SCP-999角色分配: {player.Nickname}");
                return;
            }

            try
            {
                // 步骤2: 授予教程角色模型
                player.SetRole(RoleTypeId.Tutorial, RoleChangeReason.Respawn, RoleSpawnFlags.All);

                // 延迟执行后续步骤，确保角色转换完成
                Timing.CallDelayed(0.5f, () =>
                {
                    try
                    {
                        if (player != null && player.IsAlive)
                        {
                            // 步骤3: 记录为SCP-999
                            scp999PlayerIds.Add(player.PlayerId);
                            
                            // 步骤3: 设置血量9999
                            player.MaxHealth = 9999f;
                            player.Health = 9999f;

                            // 步骤3: 设置SCP-999体型缩放
                            player.Scale = new Vector3(0.4f, 0.4f, 1f);

                            // 步骤3: 清理背包并发放物品
                            TryClearInventory(player);
                            player.AddItem(ItemType.Coin, InventorySystem.Items.ItemAddReason.AdminCommand);
                            
                            // 步骤3: 添加SCP-207效果x2
                            if (player.TryGetEffect("Scp207", out var scp207Effect))
                            {
                                // 应用高强度SCP-207效果（持续时间99999秒，避免过早消失）
                                player.EnableEffect(scp207Effect, 2, 999999f, true); // 强度=2（双倍效果）
                            }

                            // 步骤3: 传送到HCZ SCP049房间
                            TeleportToScp999SpawnPoint(player);

                            // 步骤3: 启动SCP-999效果系统（如果还没有启动）
                            if (scp999PlayerIds.Count == 1) // 只有当前玩家时启动
                            {
                            StartScp999HealSystem();
                            }

                        // 步骤3: 设置称号
                        player.GroupName = "SCP-999";
                        player.GroupColor = "green";

                            // 步骤3: 开局提示
                            player.SendHint("\n \n \n \n \n \n \n \n \n \n \n \n \n \n \n <size=25>你是<color=green>SCP-999</color>,<color=red><size=30><b>投掷硬币</b></color></size>即可传送至随机玩家身边以继续游戏，靠近你的玩家可获得缓慢治疗效果</size>", 40f);
                        }
                    }
                    catch (System.Exception ex)
                    {
                        // 静默处理异常
                    }
                });
        
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }

        private void AssignScp076(Player player)
        {
            if (player == null) return;

            // 如果"谁是内鬼"模式开启，阻止插件角色分配
            if (IsSSNGModeEnabled())
            {
                LabApi.Features.Console.Logger.Info($"[WelcomePlugin] 谁是内鬼模式已开启，阻止SCP-076角色分配: {player.Nickname}");
                return;
            }

            try
            {
                // 直接转换为SCP-076-2，不处死玩家
                // 记录为SCP-076-2
                scp076PlayerIds.Add(player.PlayerId);

                // 设置血量150
                player.MaxHealth = 150f;
                player.Health = 150f;

                // 清理背包并发放物品
                TryClearInventory(player);
                player.AddItem(ItemType.Medkit, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.Medkit, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.KeycardFacilityManager, InventorySystem.Items.ItemAddReason.AdminCommand);
                
                // 尝试多种方式添加囚鸟物品
                try
                {
                    // 方法1: 使用ItemType枚举（如果存在）
                    player.AddItem(ItemType.Jailbird, InventorySystem.Items.ItemAddReason.AdminCommand);
                    player.SendHint("囚鸟添加成功", 2f);
                }
                catch
                {
                    try
                    {
                        // 方法2: 使用ID 50
                        player.AddItem((ItemType)50, InventorySystem.Items.ItemAddReason.AdminCommand);
                        player.SendHint("囚鸟添加成功(ID50)", 2f);
                    }
                    catch
                    {
                        try
                        {
                            // 方法3: 使用SCP018作为替代（球形物品）
            player.AddItem(ItemType.SCP018, InventorySystem.Items.ItemAddReason.AdminCommand);
                            player.SendHint("囚鸟物品添加失败，已用SCP018替代", 3f);
                        }
                        catch
                        {
                            player.SendHint("囚鸟物品添加失败", 3f);
                        }
                    }
                }

                // 设置角色称号
                SetScp076Badge(player);

                // 应用SCP-076-2的特殊效果
                ApplyScp076Effects(player);

                // 开局提示：你是SCP-076-2，你无法捡起任何药品除外的物品
            
                player.SendHint("\n \n \n \n \n \n \n \n \n \n \n \n \n \n \n <size=25>你是<color=blue>SCP-076-2</color>，拥有超乎常人的速度，无法捡起任何物品，囚鸟击中对手时会恢复一定血量</size>", 180f);
            }
            catch (System.Exception ex)
            {
            }
        }

        private void AssignDragonMaster(Player player)
        {
            if (player == null) return;

            try
            {
                // 记录为驯龙高手
                dragonMasterPlayerIds.Add(player.PlayerId);
                
                // 设置血量121
                player.MaxHealth = 121f;
                player.Health = 121f;

                // 设置驯龙高手体型缩放
                player.Scale = new Vector3(0.5f, 0.5f, 0.5f);

                // 清理背包并发放物品
                TryClearInventory(player);
                player.AddItem(ItemType.Coin, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.ArmorHeavy, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.Lantern, InventorySystem.Items.ItemAddReason.AdminCommand);

            // 设置称号
            player.GroupName = "驯龙高手";
            player.GroupColor = "purple";

                // 传送到GR18房间
                TeleportToGr18Room(player);

                // 开局提示
                player.SendHint("\n \n \n \n \n \n \n \n \n \n \n \n \n \n \n <size=25>你是<color=purple>驯龙高手</color>，丢下硬币从观察者中召唤无牙仔！</size>", 40f);
                
                LabApi.Features.Console.Logger.Info($"[驯龙高手] 玩家 {player.Nickname} 被设置为驯龙高手");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[驯龙高手] 设置失败: {ex.Message}");
            }
        }

        private void AssignToothless(Player player)
        {
            if (player == null) return;

            try
            {
                // 记录为无牙仔
                toothlessPlayerIds.Add(player.PlayerId);
                
                // 设置血量125
                player.MaxHealth = 125f;
                player.Health = 125f;

                // 设置无牙仔体型缩放
                player.Scale = new Vector3(0.6f, 0.6f, 1f);

                // 清理背包并发放物品
                TryClearInventory(player);
                player.AddItem(ItemType.GunCom45, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.ArmorHeavy, InventorySystem.Items.ItemAddReason.AdminCommand);

            // 设置称号
            player.GroupName = "无牙仔";
            player.GroupColor = "pink";

                LabApi.Features.Console.Logger.Info($"[无牙仔] 玩家 {player.Nickname} 被设置为无牙仔");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[无牙仔] 设置失败: {ex.Message}");
            }
        }

        private void TeleportToGr18Room(Player player)
        {
            if (player == null) return;

            try
            {
                // 尝试传送到GR18房间
                var gr18Rooms = Room.Get(RoomName.LczToilets);
                if (gr18Rooms != null && gr18Rooms.Count() > 0)
                {
                    var gr18Room = gr18Rooms.FirstOrDefault();
                    var spawnPosition = gr18Room.Position;
                    // 向上传送两格，防止遁地掉虚空
                    spawnPosition.y += 2f;
                    player.Position = spawnPosition;
                    player.SendHint("已传送到GR18房间", 2f);
                    return;
                }
                
                // 如果找不到GR18房间，传送到入口区随机房间
                var entranceRooms = Room.Get(FacilityZone.Entrance);
                if (entranceRooms != null && entranceRooms.Count() > 0)
                {
                    var random = new System.Random();
                    var randomRoom = entranceRooms.ElementAt(random.Next(entranceRooms.Count()));
                    var spawnPosition = randomRoom.Position;
                    spawnPosition.y += 2f;
                    player.Position = spawnPosition;
                    player.SendHint("已传送到入口区随机房间", 2f);
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[驯龙高手] 传送失败: {ex.Message}");
            }
        }

    private void SetScp076Badge(Player player)
    {
        if (player == null) return;
        
        try
        {
            // 设置组名和颜色
            player.GroupName = "SCP-076-2";
            player.GroupColor = "red";
        }
        catch { }
    }

    private void RemoveScp076Badge(Player player)
    {
        if (player == null) return;
        
        try
        {
            // 清除组名和颜色
            player.GroupName = null;
            player.GroupColor = null;
        }
        catch { }
    }

    private void SetCnxBadge(Player player)
    {
        if (player == null) return;
        
        try
        {
            // 设置组名和颜色
            player.GroupName = "SCP-CN-X";
            player.GroupColor = "red";
        }
        catch { }
    }

    private void RemoveCnxBadge(Player player)
    {
        if (player == null) return;
        
        try
        {
            // 清除组名和颜色
            player.GroupName = null;
            player.GroupColor = null;
        }
        catch { }
    }

    private void SetScp181Badge(Player player)
    {
        if (player == null) return;
        
        try
        {
            // 设置组名和颜色
            player.GroupName = "SCP-181";
            player.GroupColor = "yellow";
        }
        catch { }
    }

    private void RemoveScp181Badge(Player player)
    {
        if (player == null) return;
        
        try
        {
            // 清除组名和颜色
            player.GroupName = null;
            player.GroupColor = null;
        }
        catch { }
    }

        private void StartScp181NegativeEffectCleanup(Player player)
        {
            if (player == null) return;
            
            try
            {
                // 每0.1秒清理SCP-181的负面效果
                Timing.CallDelayed(0.1f, () =>
                {
                    if (player != null && IsScp181(player) && player.IsAlive)
                    {
                        try
                        {
                            // 只清理负面效果，保留正面效果
                            ClearNegativeEffects(player);
                            
                            // 继续下一次清理
                            StartScp181NegativeEffectCleanup(player);
                        }
                        catch { }
                    }
                });
            }
            catch { }
        }

        private void ClearNegativeEffects(Player player)
        {
            if (player == null) return;
            
            try
            {
                // 只清理负面效果，保留正面效果
                var negativeEffects = new[]
                {
                    // 伤害和状态异常
                    "Bleeding", "Burned", "Poisoned", "Hemorrhage", "Corroding", "PocketCorroding",
                    "Asphyxiated", "Decontaminating", "Hypothermia", "SeveredHands", "Stained",
                    "Traumatized",
                    
                    // 感官障碍
                    "Concussed", "Deafened", "Flashed", "Amnesia",
                    
                    // 移动限制
                    "Sinkhole", "Ensnared", "Disabled",
                    
                    // SCP相关负面效果
                    "SCP096", "SCP173", "AntiScp207",
                    
                    // 其他负面效果
                    "Enraged", "Scanned", "Spawning"
                };

                var clearedCount = 0;
                foreach (var effectName in negativeEffects)
                {
                    try
                    {
                        if (player.TryGetEffect(effectName, out var effect))
                        {
                            player.DisableEffect(effect);
                            clearedCount++;
                        }
                    }
                    catch { }
                }
                

            }
            catch { }
        }

        private void ApplyScp076Effects(Player player)
        {
            if (player == null) return;
            
            try
            {
                // 添加MovementBoost速度提升效果
                if (player.TryGetEffect("MovementBoost", out var movementEffect))
                {
                    player.EnableEffect(movementEffect, (byte)40, float.MaxValue, true);
                }
                else
                {
                }
                
                // 添加Exhausted效果（不消耗体力）
                if (player.TryGetEffect("Exhausted", out var exhaustedEffect))
                {
                    player.EnableEffect(exhaustedEffect, (byte)1, float.MaxValue, true);
                }
                else
                {
                }
            }
            catch (System.Exception ex)
            {
            }
        }

        private void OnPickingUpItem(PlayerPickingUpItemEventArgs ev)
        {
            try
            {
                // 友利奈绪物品拾取限制
                if (ev.Player != null && !ev.Player.IsAlive) return;
                if (yuriNaoPlayerIds.Contains(ev.Player.PlayerId))
                {
                    ev.IsAllowed = false;
                    ev.Player.SendHint("友利奈绪无法拾取物品", 2f);
                    return;
                }

                LabApi.Features.Console.Logger.Info($"[拾取检测] LabAPI处理器被调用 - 玩家 {ev.Player?.Nickname} 尝试拾取物品");
                
                // 检查是否是特殊医疗包
                if (ev.Player != null && ev.Pickup != null)
                {
                    var typeProp = ev.Pickup.GetType().GetProperty("Type");
                    var serialProp = ev.Pickup.GetType().GetProperty("Serial");
                    
                    if (typeProp != null && serialProp != null)
                    {
                        var itemTypeValue = typeProp.GetValue(ev.Pickup);
                        var serialValue = serialProp.GetValue(ev.Pickup);
                        
                        if (itemTypeValue is ItemType itemType && serialValue is ushort serial)
                        {
                            LabApi.Features.Console.Logger.Info($"[拾取检测] 物品类型: {itemType}, 序列号: {serial}");
                            
                            if (itemType == ItemType.Medkit && specialMedicalPackSerials.Contains(serial))
                            {
                                LabApi.Features.Console.Logger.Info($"[特殊医疗包] 检测到特殊医疗包，序列号: {serial}");
                                
                                // 检测捡起者是否为SCP-999
                                if (IsScp999(ev.Player))
                                {
                                    LabApi.Features.Console.Logger.Info($"[特殊医疗包] SCP-999尝试拾取特殊医疗包，阻止并重新生成");
                                    
                                    // SCP-999无法拾取，阻止拾取
                                    ev.IsAllowed = false;
                                    
                                    // 在原地重新生成一个特殊医疗包
                                    Timing.CallDelayed(0.1f, () =>
                                    {
                                        try
                                        {
                                            // 获取原位置
                                            var originalPosition = ev.Pickup.Position;
                                            
                                            // 删除原来的物品
                                            if (ev.Pickup != null)
                                            {
                                                var destroyMethod = ev.Pickup.GetType().GetMethod("Destroy", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                                if (destroyMethod != null)
                                                {
                                                    destroyMethod.Invoke(ev.Pickup, null);
                                                }
                                            }
                                            
                                            // 在原位置重新生成特殊医疗包
                                            var newPickup = Pickup.Create(ItemType.Medkit, originalPosition);
                                            if (newPickup != null)
                                            {
                                                // 记录新的序列号
                                                specialMedicalPackSerials.Add(newPickup.Serial);
                                                specialMedicalPackPositions.Add(newPickup.Serial, originalPosition);
                                                LabApi.Features.Console.Logger.Info($"[特殊医疗包] 为SCP-999重新生成了特殊医疗包，新序列号: {newPickup.Serial}");
                                            }
                                        }
                                        catch (System.Exception ex)
                                        {
                                            LabApi.Features.Console.Logger.Error($"[特殊医疗包] SCP-999重新生成失败: {ex.Message}");
                                        }
                                    });
                                    return;
                                }
                                
                                // 非SCP-999的正常流程
                                LabApi.Features.Console.Logger.Info($"[特殊医疗包] 非SCP-999玩家拾取，执行正常流程");
                                
                                // 参考大型500的成功逻辑：直接阻止拾取
                                ev.IsAllowed = false;
                                
                                // 从记录中移除
                                specialMedicalPackSerials.Remove(serial);
                                specialMedicalPackPositions.Remove(serial);
                                
                                // 删除医疗包（参考大型500的删除逻辑）
                                Timing.CallDelayed(0.1f, () =>
                                {
                                    try
                                    {
                                        // 删除原来的物品
                                        if (ev.Pickup != null)
                                        {
                                            var destroyMethod = ev.Pickup.GetType().GetMethod("Destroy", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                            if (destroyMethod != null)
                                            {
                                                destroyMethod.Invoke(ev.Pickup, null);
                                            }
                                        }
                                        
                                        // 触发随机效果
                                        ApplySpecialMedicalPackEffect(ev.Player);
                                    }
                                    catch (System.Exception ex)
                                    {
                                        LabApi.Features.Console.Logger.Error($"[特殊医疗包] 删除和效果应用失败: {ex.Message}");
                                    }
                                });
                                return;
                            }
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[拾取检测] 处理失败: {ex.Message}");
            }

            // SCP-999禁止拾取任何物品
            if (ev.Player != null && IsScp999(ev.Player))
            {
                ev.IsAllowed = false;
                ev.Player.SendHint("SCP-999无法拾取物品", 2f);
                return;
            }


            // SCP-181幸运拾取机制
            if (ev.Player != null && IsScp181(ev.Player))
            {
                HandleScp181LuckyPickup(ev.Player, ev.Pickup);
            }
            
            // 超大物品拾取处理
            if (ev.Player != null && ev.Pickup != null)
            {
                HandleGiantItemPickup(ev.Player, ev.Pickup, ev);
            }
            
            // 12倍SCP-500拾取处理
            if (ev.Player != null && ev.Pickup != null)
            {
                HandleGiantScp500PickupAttempt(ev.Player, ev.Pickup, ev);
            }
            

            // SCP-CN-X可以捡起医疗物品，但无法捡起其他物品
            if (IsCnx(ev.Player))
            {
                var cnxTypeProp = ev.Pickup?.GetType().GetProperty("ItemType");
                if (cnxTypeProp == null) { ev.IsAllowed = false; return; }
                if (!(cnxTypeProp.GetValue(ev.Pickup) is ItemType cnxItemType)) { ev.IsAllowed = false; return; }

                // 允许捡起医疗物品，禁止捡起其他物品
                if (IsMedical(cnxItemType))
                {
                    // 允许捡起医疗物品
                    ev.IsAllowed = true;
                }
                else
                {
                    // 禁止捡起非医疗物品
                    ev.IsAllowed = false;
                    ev.Player.SendHint("你无法捡起该物品", 1f);
                }
                return;
            }

            // SCP-076-2无法捡起除药品外任何物品
            if (IsScp076(ev.Player))
            {
                var scp076TypeProp = ev.Pickup?.GetType().GetProperty("ItemType");
                if (scp076TypeProp == null) { ev.IsAllowed = false; return; }
                if (!(scp076TypeProp.GetValue(ev.Pickup) is ItemType scp076ItemType)) { ev.IsAllowed = false; return; }

                if (!IsMedical(scp076ItemType))
            {
                ev.IsAllowed = false;
                    ev.Player.SendHint("你无法捡起该物品", 1f);
                return;
                }
            }
        }

        // 处理超大物品拾取
        // 处理超大物品拾取 - 简化版本
        private void HandleGiantItemPickup(Player player, object pickup, PlayerPickingUpItemEventArgs ev)
        {
            try
            {
                
                // 获取物品类型
                var typeProp = pickup?.GetType().GetProperty("Type");
                if (typeProp == null)
                {
                    return;
                }
                
                var itemTypeValue = typeProp.GetValue(pickup);
                
                if (!(itemTypeValue is ItemType itemType)) 
                {
                    return;
                }
                
                
                // 获取玩家位置
                var playerPosition = player.Position;
                
                // 检查是否是超大SCP-500（通过位置判断）
                if (itemType == ItemType.SCP500)
                {
                    bool isNearGiantScp500 = false;
                    
                    // 检查是否在GATEA附近
                    if (giantScp500Position1 != Vector3.zero && Vector3.Distance(playerPosition, giantScp500Position1) <= 3f)
                    {
                        isNearGiantScp500 = true;
                    }
                    // 检查是否在GATEB附近
                    else if (giantScp500Position2 != Vector3.zero && Vector3.Distance(playerPosition, giantScp500Position2) <= 3f)
                    {
                        isNearGiantScp500 = true;
                    }
                    
                    
                    if (isNearGiantScp500)
                    {
                        
                        // 检查玩家拾取次数
                        if (!giantScp500PickupCount.ContainsKey(player.PlayerId))
                            giantScp500PickupCount[player.PlayerId] = 0;

                        // 阻止拾取，但给玩家奖励物品（如果还有次数）
                        ev.IsAllowed = false;

                        // 增加计数
                        giantScp500PickupCount[player.PlayerId]++;
                        var pickupCount = giantScp500PickupCount[player.PlayerId];

                        // 延迟给玩家奖励物品
                        Timing.CallDelayed(0.1f, () =>
                        {
                            try
                            {
                                // 根据拾取次数给予不同物品
                        if (pickupCount <= 3)
                        {
                                    switch (pickupCount)
                                    {
                                        case 1:
                                            // 第一次：随机获得SCP207，SCP018，对讲机，SCP244a，肾上腺素其中之一
                                            var randomItems1 = new ItemType[]
                                            {
                                                ItemType.SCP207,    // 可乐
                                                ItemType.SCP018,    // 弹跳球
                                                ItemType.Radio,      // 对讲机
                                                ItemType.SCP244a,   // SCP-244a
                                                ItemType.Adrenaline // 肾上腺素
                                            };
                                            var randomItem1 = randomItems1[UnityEngine.Random.Range(0, randomItems1.Length)];
                                            player.AddItem(randomItem1);
                                            string itemName1 = GetItemDisplayName(randomItem1);
                                            player.SendHint($"拾取次数(1/3) - 获得{itemName1}", 3f);
                                            break;
                                        case 2:
                                            // 第二次：随机获得SCP207，SCP018，对讲机，SCP244a，肾上腺素其中之一
                                            var randomItems2 = new ItemType[]
                                            {
                                                ItemType.SCP207,    // 可乐
                                                ItemType.SCP018,    // 弹跳球
                                                ItemType.Radio,      // 对讲机
                                                ItemType.SCP244a,   // SCP-244a
                                                ItemType.Adrenaline // 肾上腺素
                                            };
                                            var randomItem2 = randomItems2[UnityEngine.Random.Range(0, randomItems2.Length)];
                                            player.AddItem(randomItem2);
                                            string itemName2 = GetItemDisplayName(randomItem2);
                                            player.SendHint($"拾取次数(2/3) - 获得{itemName2}", 3f);
                                            break;
                                        case 3:
                                            // 第三次：随机获得SCP207，SCP018，对讲机，SCP244a，肾上腺素其中之一
                                            var randomItems3 = new ItemType[]
                                            {
                                                ItemType.SCP207,    // 可乐
                                                ItemType.SCP018,    // 弹跳球
                                                ItemType.Radio,      // 对讲机
                                                ItemType.SCP244a,   // SCP-244a
                                                ItemType.Adrenaline // 肾上腺素
                                            };
                                            var randomItem3 = randomItems3[UnityEngine.Random.Range(0, randomItems3.Length)];
                                            player.AddItem(randomItem3);
                                            string itemName3 = GetItemDisplayName(randomItem3);
                                            player.SendHint($"拾取次数(3/3) - 获得{itemName3}", 3f);
                                            break;
                                    }
                        }
                        else
                        {
                                    // 超过3次，不给物品但提示
                                    player.SendHint("剩余部分留给其他更需要的人吧", 3f);
                                }

                                // 删除原来的物品
                                if (pickup != null)
                                {
                                    var destroyMethod = pickup.GetType().GetMethod("Destroy", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                    if (destroyMethod != null)
                                    {
                                        destroyMethod.Invoke(pickup, null);
                                    }
                                }

                                // 立即在原地刷新一个新的
                                Timing.CallDelayed(0.05f, () =>
                        {
                            try
                            {
                                // 确定刷新位置
                                Vector3 refreshPosition = Vector3.zero;
                                        if (giantScp500Position1 != Vector3.zero && Vector3.Distance(playerPosition, giantScp500Position1) <= 3f)
                                {
                                            refreshPosition = giantScp500Position1;
                                }
                                        else if (giantScp500Position2 != Vector3.zero && Vector3.Distance(playerPosition, giantScp500Position2) <= 3f)
                                {
                                            refreshPosition = giantScp500Position2;
                                }
                                
                                if (refreshPosition != Vector3.zero)
                                {
                                            var giantScale = new Vector3(13f, 13f, 13f);
                                            var newPickup = Pickup.Create(ItemType.SCP500, refreshPosition, Quaternion.identity, giantScale);
                                    if (newPickup != null)
                                    {
                                        newPickup.Spawn();
                                    }
                                }
                                    }
                                    catch (System.Exception ex)
                                    {
                                    }
                                });
                            }
                            catch (System.Exception ex)
                            {
                            }
                        });
                    }
                    else
                    {
                    }
                }
                
                // 检查是否是超大SCP-1853（通过位置判断）
                if (itemType == ItemType.SCP1853)
                {
                    bool isNearGiantScp1853 = false;
                    
                    // 检查是否在检查点附近
                    if (giantScp1853Position != Vector3.zero && Vector3.Distance(playerPosition, giantScp1853Position) <= 3f)
                    {
                        isNearGiantScp1853 = true;
                    }
                    
                    
                    if (isNearGiantScp1853)
                    {
                        
                        // 检查玩家拾取次数
                        if (!giantScp1853PickupCount.ContainsKey(player.PlayerId))
                            giantScp1853PickupCount[player.PlayerId] = 0;
                        
                        // 阻止拾取，但给玩家奖励物品（如果还有次数）
                        ev.IsAllowed = false;
                        
                        // 增加计数
                        giantScp1853PickupCount[player.PlayerId]++;
                        var pickupCount = giantScp1853PickupCount[player.PlayerId];
                        
                        // 延迟给玩家奖励物品
                        Timing.CallDelayed(0.1f, () =>
                        {
                            try
                            {
                                // 根据拾取次数给予不同物品
                                if (pickupCount <= 3)
                                {
                                    switch (pickupCount)
                                    {
                                        case 1:
                                            // 第一次：可乐
                                            player.AddItem(ItemType.SCP207); // 可乐
                                            player.SendHint("拾取次数 (1/3) - 获得可乐", 3f);
                                            break;
                                        case 2:
                                            // 第二次：伟哥
                                            GiveViagraToPlayer(player);
                                            player.SendHint("拾取次数(2/3) - 获得伟哥", 3f);
                                            break;
                                        case 3:
                                            // 第三次：随机物品
                                            GiveRandomItemToPlayer(player);
                                            player.SendHint("拾取次数(3/3) - 获得随机物品", 3f);
                                            break;
                                    }
                                }
                                else
                                {
                                    // 超过3次，不给物品但提示
                                    player.SendHint("剩余部分留给其他更需要的人吧", 3f);
                                }
                                
                                // 删除原来的物品
                                if (pickup != null)
                                {
                                    var destroyMethod = pickup.GetType().GetMethod("Destroy", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                    if (destroyMethod != null)
                                    {
                                        destroyMethod.Invoke(pickup, null);
                                    }
                                }
                                
                                // 立即在原地刷新一个新的
                                Timing.CallDelayed(0.05f, () =>
                                {
                                    try
                                    {
                                        var giantScale = new Vector3(5f, 5f, 5f);
                                        var newPickup = Pickup.Create(ItemType.SCP1853, giantScp1853Position, Quaternion.identity, giantScale);
                                        if (newPickup != null)
                                        {
                                            newPickup.Spawn();
                                        }
                                    }
                                    catch (System.Exception ex)
                                    {
                                    }
                                });
                            }
                            catch (System.Exception ex)
                            {
                            }
                        });
                    }
                    else
                    {
                    }
                }
            }
            catch (System.Exception ex)
            {
            }
        }
        
        // 给予伟哥给玩家
        private void GiveViagraToPlayer(Player player)
        {
            try
            {
                // 伟哥使用肾上腺素模型
                player.AddItem(ItemType.Adrenaline);
                
                // 标记玩家有伟哥
                viagraUsers.Add(player.PlayerId);
                
                // 启动伟哥持续提示
                StartViagraHint(player);
                
                player.SendHint("<size=25>这是伟哥，使用后可获得超高的移速以让你快速脱险</size>", 5f);
            }
            catch (System.Exception ex)
            {
            }
        }
        
        // 伟哥持续提示协程
        private IEnumerator<float> ViagraHintCoroutine()
        {
            while (viagraHintCoroutineRunning)
            {
                try
                {
                    // 检查所有正在显示伟哥提示的玩家
                    var playersToRemove = new List<int>();
                    
                    foreach (var playerId in viagraHintPlayers.ToList())
                    {
                        var player = Player.Get(playerId);
                        if (player == null)
                        {
                            playersToRemove.Add(playerId);
                            continue;
                        }
                        
                        // 检查玩家是否手持肾上腺素（伟哥）
                        bool hasViagra = false;
                        try
                        {
                            // 使用反射获取玩家当前手持的物品
                            var currentItemProp = player.GetType().GetProperty("CurrentItem");
                            if (currentItemProp != null)
                            {
                                var currentItem = currentItemProp.GetValue(player);
                                if (currentItem != null)
                                {
                                    var itemTypeProp = currentItem.GetType().GetProperty("Type");
                                    if (itemTypeProp != null)
                                    {
                                        var itemType = itemTypeProp.GetValue(currentItem);
                                        if (itemType is ItemType type && type == ItemType.Adrenaline)
                                        {
                                            hasViagra = true;
                                        }
                                    }
                                }
                            }
                        }
                        catch
                        {
                            // 静默处理反射失败
                        }
                        
                        if (hasViagra)
                        {
                            // 玩家手持伟哥，发送提示
                            player.SendHint("这是伟哥", 1.1f); // 稍微超过1秒，确保持续显示
                        }
                        else
                        {
                            // 玩家不再手持伟哥，停止提示
                            playersToRemove.Add(playerId);
                        }
                    }
                    
                    // 移除不再需要提示的玩家
                    foreach (var playerId in playersToRemove)
                    {
                        viagraHintPlayers.Remove(playerId);
                    }
                    
                    // 如果没有玩家需要提示，停止协程
                    if (viagraHintPlayers.Count == 0)
                    {
                        viagraHintCoroutineRunning = false;
                        yield break;
                    }
                }
                catch (System.Exception ex)
                {
                    // 静默处理异常
                }
                
                yield return Timing.WaitForSeconds(1f); // 每秒检查一次
            }
        }
        
        // 启动伟哥提示
        private void StartViagraHint(Player player)
        {
            if (player == null) return;
            
            viagraHintPlayers.Add(player.PlayerId);
            
            if (!viagraHintCoroutineRunning)
            {
                viagraHintCoroutineRunning = true;
                Timing.RunCoroutine(ViagraHintCoroutine());
            }
        }
        
        // 停止伟哥提示
        private void StopViagraHint(Player player)
        {
            if (player == null) return;
            
            viagraHintPlayers.Remove(player.PlayerId);
            
            if (viagraHintPlayers.Count == 0)
            {
                viagraHintCoroutineRunning = false;
            }
        }
        
        // SCP治疗系统
        private void StartScpHealSystem()
        {
            // 停止旧的协程（如果存在）
            Timing.KillCoroutines("ScpHealCoroutine");
            // 启动新的协程
                scpHealCoroutineRunning = true;
            Timing.RunCoroutine(ScpHealCoroutine(), "ScpHealCoroutine");
        }
        
        private IEnumerator<float> ScpHealCoroutine()
        {
            while (scpHealCoroutineRunning)
            {
                yield return MEC.Timing.WaitForSeconds(1f);
                
                if (!scpHealCoroutineRunning) break;
                
                // 获取所有SCP玩家
                var scpPlayers = Player.List.Where(p => p != null && IsScpRole(p.Role)).ToList();
                
                // 检查是否还有SCP玩家，如果没有则停止协程
                if (scpPlayers.Count < 2)
                {
                    scpHealCoroutineRunning = false;
                    break; // 退出协程
                }
                
                foreach (var scpPlayer in scpPlayers)
                {
                    if (scpPlayer == null || scpPlayer.Health >= scpPlayer.MaxHealth) continue;
                    
                    // 检查是否靠近其他SCP
                    bool nearOtherScp = false;
                    foreach (var otherScp in scpPlayers)
                    {
                        if (otherScp == null || otherScp == scpPlayer) continue;
                        
                        float distance = Vector3.Distance(scpPlayer.Position, otherScp.Position);
                        if (distance <= 5f) // 5米范围内
                        {
                            nearOtherScp = true;
                            break;
                        }
                    }
                    
                    if (nearOtherScp)
                    {
                        // 恢复5HP
                        float newHealth = Mathf.Min(scpPlayer.Health + 5f, scpPlayer.MaxHealth);
                        scpPlayer.Health = newHealth;
                        
                        // 发送提示
                        scpPlayer.SendHint("靠近其他SCP单位，生命值恢复中...", 1f);
                    }
                }
            }
        }
        
        // SCP-CN-X回血系统
        private void StartCnxHealSystem()
        {
            // 停止旧的协程（如果存在）
            Timing.KillCoroutines("CnxHealCoroutine");
            // 启动新的协程
            cnxHealCoroutineRunning = true;
            Timing.RunCoroutine(CnxHealCoroutine(), "CnxHealCoroutine");
        }
        
        private IEnumerator<float> CnxHealCoroutine()
        {
            while (cnxHealCoroutineRunning)
            {
                yield return MEC.Timing.WaitForSeconds(1f);
                
                if (!cnxHealCoroutineRunning) break;
                
                // 获取所有SCP-CN-X玩家
                var cnxPlayers = Player.List.Where(p => p != null && IsCnx(p) && p.IsAlive).ToList();
                
                foreach (var cnxPlayer in cnxPlayers)
                {
                    if (cnxPlayer == null) continue;
                    
                    try
                    {
                        // 检查玩家是否站立不动
                        Vector3 currentPosition = cnxPlayer.Position;
                        
                        // 获取上次位置
                        if (!cnxLastPositions.ContainsKey(cnxPlayer.PlayerId))
                        {
                            cnxLastPositions[cnxPlayer.PlayerId] = currentPosition;
                            continue;
                        }
                        
                        Vector3 lastPosition = cnxLastPositions[cnxPlayer.PlayerId];
                        float distance = Vector3.Distance(currentPosition, lastPosition);
                        
                        // 如果移动距离小于0.1米，认为是站立不动
                        if (distance < 0.1f)
                        {
                            // 站立不动，恢复3HP
                            if (cnxPlayer.Health < cnxPlayer.MaxHealth)
                            {
                                float newHealth = Mathf.Min(cnxPlayer.Health + 3f, cnxPlayer.MaxHealth);
                                cnxPlayer.Health = newHealth;
                            }
                        }
                        
                        // 更新位置
                        cnxLastPositions[cnxPlayer.PlayerId] = currentPosition;
                    }
                    catch (System.Exception ex)
                    {
                        // 静默处理异常
                    }
                }
            }
        }
        
        
        private List<ItemType> GetPlayerInventoryItems(Player player)
        {
            var items = new List<ItemType>();
            
            try
            {
                if (player == null) return items;
                
                // LabApi.Features.Console.Logger.Info($"🔍 开始获取玩家 {player.Nickname} 的背包物品");
                
                // 方法1: 使用LabAPI的Inventory属性
                if (player.Inventory != null)
                {
                    // LabApi.Features.Console.Logger.Info($"🔍 使用LabAPI Inventory属性");
                    
                    // 尝试直接访问Items属性
                    var itemsProp = player.Inventory.GetType().GetProperty("Items");
                    if (itemsProp != null)
                    {
                        var itemsCollection = itemsProp.GetValue(player.Inventory);
                        if (itemsCollection is System.Collections.IEnumerable enumerable)
                        {
                            int count = 0;
                            foreach (var item in enumerable)
                            {
                                if (item != null)
                                {
                                    count++;
                                    // LabApi.Features.Console.Logger.Info($"🔍 物品 {count}：{item.GetType().Name}");
                                    
                                    // 尝试获取ItemType
                                    var itemTypeProp = item.GetType().GetProperty("ItemType");
                                    if (itemTypeProp != null)
                                    {
                                        var itemType = itemTypeProp.GetValue(item);
                                        if (itemType is ItemType type)
                                        {
                                            items.Add(type);
                                            // LabApi.Features.Console.Logger.Info($"🔍 成功添加物品：{type}");
                                        }
                                    }
                                }
                            }
                            // LabApi.Features.Console.Logger.Info($"🔍 总共找到 {count} 个物品，成功解析 {items.Count} 个");
                        }
                    }
                }
                
                // 方法2: 如果方法1失败，使用反射
                if (items.Count == 0)
                {
                    // LabApi.Features.Console.Logger.Info($"🔍 方法1失败，尝试反射方法");
                    
                    var inventoryProp = player.GetType().GetProperty("Inventory");
                    if (inventoryProp != null)
                    {
                        var inventory = inventoryProp.GetValue(player);
                        if (inventory != null)
                        {
                            // LabApi.Features.Console.Logger.Info($"🔍 获取到Inventory对象：{inventory.GetType().Name}");
                            
                            // 尝试多种可能的属性名
                            string[] possibleItemProperties = { "Items", "UserItems", "InventoryItems", "ItemList", "AllItems" };
                            
                            foreach (var propName in possibleItemProperties)
                            {
                                var itemsProp = inventory.GetType().GetProperty(propName);
                                if (itemsProp != null)
                                {
                                    // LabApi.Features.Console.Logger.Info($"🔍 找到属性：{propName}");
                                    
                                    var itemsCollection = itemsProp.GetValue(inventory);
                                    if (itemsCollection != null)
                                    {
                                        // LabApi.Features.Console.Logger.Info($"🔍 获取到集合：{itemsCollection.GetType().Name}");
                                        
                                        if (itemsCollection is System.Collections.IEnumerable enumerable)
                                        {
                                            int count = 0;
                                            foreach (var item in enumerable)
                                            {
                                                if (item != null)
                                                {
                                                    count++;
                                                    // LabApi.Features.Console.Logger.Info($"🔍 物品 {count}：{item.GetType().Name}");
                                                    
                                                    // 尝试多种可能的ItemType属性名
                                                    string[] possibleTypeProperties = { "ItemType", "Type", "Item", "ItemId" };
                                                    
                                                    foreach (var typePropName in possibleTypeProperties)
                                                    {
                                                        var itemTypeProp = item.GetType().GetProperty(typePropName);
                                                        if (itemTypeProp != null)
                                                        {
                                                            var itemType = itemTypeProp.GetValue(item);
                                                            // LabApi.Features.Console.Logger.Info($"🔍 物品类型属性 {typePropName}：{itemType}");
                                                            
                                                            if (itemType is ItemType type)
                                                            {
                                                                items.Add(type);
                                                                // LabApi.Features.Console.Logger.Info($"🔍 成功添加物品：{type}");
                                                                break;
                                                            }
                                                        }
                                                    }
                                                }
                                            }
                                            // LabApi.Features.Console.Logger.Info($"🔍 总共找到 {count} 个物品，成功解析 {items.Count} 个");
                                            
                                            if (items.Count > 0)
                                            {
                                                break; // 找到物品就退出
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                
                // 方法3: 如果前两种方法都失败，尝试其他方法
                if (items.Count == 0)
                {
                    // LabApi.Features.Console.Logger.Info($"🔍 前两种方法失败，尝试其他方法");
                    
                    // 尝试直接访问player的属性
                    var directItemsProp = player.GetType().GetProperty("Items");
                    if (directItemsProp != null)
                    {
                        var directItems = directItemsProp.GetValue(player);
                        if (directItems is System.Collections.IEnumerable directEnumerable)
                        {
                            foreach (var item in directEnumerable)
                            {
                                if (item != null)
                                {
                                    var itemTypeProp = item.GetType().GetProperty("ItemType");
                                    if (itemTypeProp != null)
                                    {
                                        var itemType = itemTypeProp.GetValue(item);
                                        if (itemType is ItemType type)
                                        {
                                            items.Add(type);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                
                // LabApi.Features.Console.Logger.Info($"🔍 玩家 {player.Nickname} 背包物品：{string.Join(", ", items)}");
            }
            catch (System.Exception ex)
            {
                // LabApi.Features.Console.Logger.Info($"❌ 获取玩家物品失败：{ex.Message}");
                // LabApi.Features.Console.Logger.Info($"❌ 异常堆栈：{ex.StackTrace}");
            }
            
            return items;
        }
        
        
        private void RemoveItemFromPlayer(Player player, ItemType itemType)
        {
            try
            {
                if (player == null) return;
                
                // 使用LabAPI的RemoveItem方法
                player.RemoveItem(itemType, 1);
                
                // LabApi.Features.Console.Logger.Info($"🔍 从玩家 {player.Nickname} 移除物品：{itemType}");
            }
            catch (System.Exception ex)
            {
                // LabApi.Features.Console.Logger.Info($"❌ 移除玩家物品失败：{ex.Message}");
            }
        }
        
        
        // 给予随机物品给玩家
        private void GiveRandomItemToPlayer(Player player)
        {
            try
            {
                var randomItems = new ItemType[]
                {
                    ItemType.Flashlight,
                    ItemType.Medkit,
                    ItemType.Adrenaline,
                    ItemType.SCP500,
                    ItemType.SCP207,
                    ItemType.KeycardJanitor,
                    ItemType.KeycardScientist,
                    ItemType.GunCOM15,
                    ItemType.GunCOM18
                };
                
                var randomItem = randomItems[UnityEngine.Random.Range(0, randomItems.Length)];
                player.AddItem(randomItem);
                
                // 如果是武器，给予弹药
                if (IsWeapon(randomItem))
                {
                    player.AddAmmo(ItemType.Ammo9x19, 30);
                }
                
                // LabApi.Features.Console.Logger.Info($"🎁 玩家 {player.PlayerId} 获得随机物品：{randomItem}");
            }
            catch (System.Exception ex)
            {
                // LabApi.Features.Console.Logger.Info($"❌ 给予随机物品失败：{ex.Message}");
            }
        }
        
        
        // 应用特殊医疗包的随机效果
        private void ApplySpecialMedicalPackEffect(Player player)
        {
            try
            {
                if (player == null) return;

                var random = new System.Random();
                int effectIndex = random.Next(1, 9); // 1-8的随机数（删除了致命效果和断手效果）

                switch (effectIndex)
                {
                    case 1: // 获得SCP1344效果
                        ApplyScp1344Effect(player);
                        break;
                    case 2: // 获得SCP207（x2）效果
                        ApplyScp207Effect(player);
                        break;
                    case 3: // 获得sinkhole效果 40秒
                        ApplySinkholeEffect(player);
                        break;
                    case 4: // +15经验
                        AddExperience(player, 15, "特殊医疗包奖励");
                        break;
                    case 5: // 获得movement boost x20效果
                        ApplyMovementBoostEffect(player);
                        break;
                    case 6: // +30经验
                        AddExperience(player, 30, "特殊医疗包奖励");
                        break;
                    case 7: // 获得logicer机枪+300发子弹
                        ApplyLogicerEffect(player);
                        break;
                    case 8: // 若场上没有SCP999且存活人数大于3，变为SCP999，否则+80经验
                        ApplyScp999TransformationEffect(player);
                        break;
                }

                LabApi.Features.Console.Logger.Info($"[特殊医疗包] 玩家 {player.Nickname} 获得效果 {effectIndex}");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[特殊医疗包] 应用效果失败: {ex.Message}");
            }
        }

        // 效果1：获得SCP1344效果
        private void ApplyScp1344Effect(Player player)
        {
            try
            {
                if (player.TryGetEffect("Scp1344", out var effect))
                {
                    player.EnableEffect(effect, 1, 60f, true);
                }
                player.SendHint("你获得了SCP-1344效果！", 3f);
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[特殊医疗包] SCP1344效果失败: {ex.Message}");
            }
        }

        // 效果2：获得SCP207（x2）效果
        private void ApplyScp207Effect(Player player)
        {
            try
            {
                if (player.TryGetEffect("Scp207", out var effect))
                {
                    player.EnableEffect(effect, 2, 30f, true);
                }
                player.SendHint("你获得了SCP-207（x2）效果！", 3f);
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[特殊医疗包] SCP207效果失败: {ex.Message}");
            }
        }

        // 效果3：断手（severed hands）
        private void ApplySeveredHandsEffect(Player player)
        {
            try
            {
                if (player.TryGetEffect("SeveredHands", out var effect))
                {
                    player.EnableEffect(effect, 1, 30f, true);
                }
                player.SendHint("你的手被切断了！", 3f);
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[特殊医疗包] 断手效果失败: {ex.Message}");
            }
        }

        // 效果4：获得sinkhole效果 40秒
        private void ApplySinkholeEffect(Player player)
        {
            try
            {
                if (player.TryGetEffect("Sinkhole", out var effect))
                {
                    player.EnableEffect(effect, 1, 40f, true);
                }
                player.SendHint("医疗包里面有屎！", 3f);
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[特殊医疗包] 流沙效果失败: {ex.Message}");
            }
        }

        // 效果6：死亡
        private void ApplyDeathEffect(Player player)
        {
            try
            {
                player.Kill("那运气很差了");
                player.SendHint("补豪！有毒！", 1f);
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[特殊医疗包] 死亡效果失败: {ex.Message}");
            }
        }

        // 效果7：获得movement boost x20效果
        private void ApplyMovementBoostEffect(Player player)
        {
            try
            {
                if (player.TryGetEffect("MovementBoost", out var effect))
                {
                    player.EnableEffect(effect, 20, 30f, true);
                }
                player.SendHint("移速加快", 3f);
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[特殊医疗包] 移速效果失败: {ex.Message}");
            }
        }

        // 效果9：送入106口袋（pocket corroding）
        private void ApplyPocketCorrodingEffect(Player player)
        {
            try
            {
                if (player.TryGetEffect("PocketCorroding", out var effect))
                {
                    player.EnableEffect(effect, 1, 10f, true);
                }
                player.SendHint("老头从里面蹦出来给你打飞咯", 3f);
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[特殊医疗包] 106口袋效果失败: {ex.Message}");
            }
        }

        // 效果10：获得logicer机枪+300发子弹
        private void ApplyLogicerEffect(Player player)
        {
            try
            {
                player.AddItem(ItemType.GunLogicer, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddAmmo(ItemType.Ammo762x39, 300);
                player.SendHint("你获得了机枪和子弹，快点带领DD们造反去吧", 3f);
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[特殊医疗包] Logicer效果失败: {ex.Message}");
            }
        }

        // 效果11：若场上没有SCP999且存活人数大于3，变为SCP999，否则+80经验
        private void ApplyScp999TransformationEffect(Player player)
        {
            try
            {
                // 检查场上是否有SCP-999
                bool hasScp999 = scp999PlayerIds.Count > 0;
                
                // 统计存活人数
                int aliveCount = 0;
                foreach (var p in Player.List)
                {
                    if (p != null && p.IsAlive)
                    {
                        aliveCount++;
                    }
                }
                
                if (!hasScp999 && aliveCount > 3)
                {
                    // 没有SCP-999且存活人数大于3，将玩家变为SCP-999
                    AssignScp999(player);
                    player.SendHint("你被选为SCP-999！", 5f);
                }
                else
                {
                    // 有SCP-999或存活人数不足，给予80经验
                    AddExperience(player, 80, "特殊医疗包奖励");
                    if (hasScp999)
                    {
                        player.SendHint("你获得了80经验！", 3f);
                    }
                    else
                    {
                        player.SendHint("你获得了80经验！", 3f);
                    }
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[特殊医疗包] SCP999转换效果失败: {ex.Message}");
            }
        }
        
        // 处理物品使用事件
        private void OnPlayerUsedItem(PlayerUsedItemEventArgs ev)
        {
            try
            {
                if (ev.Player == null || ev.Item == null) return;

                // SCP-999硬币逻辑已迁移到专门的硬币事件处理器中
                // 这里移除硬币相关逻辑，避免重复处理
                
                // 检查是否是肾上腺素（伟哥使用肾上腺素模型）
                if (ev.Item.Type == ItemType.Adrenaline)
                {
                    // 检查玩家是否使用过伟哥
                    if (viagraUsers.Contains(ev.Player.PlayerId))
                    {
                        // 使用伟哥效果：肾上腺素 + 40倍移速，15秒
                        if (ev.Player.TryGetEffect("MovementBoost", out var movementEffect))
                        {
                            ev.Player.EnableEffect(movementEffect, (byte)40, 15f, true);
                        }
                        
                        // 停止伟哥持续提示
                        StopViagraHint(ev.Player);
                        
                        // 移除伟哥使用标记
                        viagraUsers.Remove(ev.Player.PlayerId);
                        
                        // LabApi.Features.Console.Logger.Info($"💊 玩家 {ev.Player.PlayerId} 使用伟哥，获得40倍移速");
                    }
                }
                
            }
            catch (System.Exception ex)
            {
            }
        }

        // SCP-999硬币抛出开始事件处理器
        private void OnPlayerFlippingCoin(PlayerFlippingCoinEventArgs ev)
        {
            try
            {
                if (ev.Player == null || ev.CoinItem == null) return;

                // 检查是否是SCP-999抛出硬币
                if (IsScp999(ev.Player))
                {
                    // 允许硬币正常抛出，不阻止默认行为
                    // ev.IsAllowed = true; // 默认为true，不需要设置
                    // 传送逻辑在FlippedCoin事件中处理
                }
                
                // 检查是否是小偷抛出硬币
                if (IsThief(ev.Player))
                {
                    // 小偷抛出硬币时触发偷取逻辑
                    HandleThiefCoinFlip(ev.Player);
                }

                // 检查是否是友利奈绪抛出硬币
                if (IsYuriNao(ev.Player))
                {
                    HandleYuriNaoCoinFlip(ev.Player);
                }
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }

        // SCP-999硬币抛出完成事件处理器
        private void OnPlayerFlippedCoin(PlayerFlippedCoinEventArgs ev)
        {
            try
            {
                if (ev.Player == null || ev.CoinItem == null) return;

                // 检查是否是SCP-999抛出硬币完成
                if (IsScp999(ev.Player))
                {
                    // 执行传送功能（HandleScp999CoinTeleport已包含硬币刷新逻辑）
                    HandleScp999CoinTeleport(ev.Player);
                }
                
                // 小偷的偷取逻辑已经在FlippingCoin事件中处理，这里不需要重复处理
                // 避免重复偷取物品
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }
        
        private void OnPlayerPickedUpItem(PlayerPickedUpItemEventArgs ev)
        {
            try
            {
                // 检查是否是特殊医疗包
                if (ev.Player != null && ev.Item != null && ev.Item.Type == ItemType.Medkit && specialMedicalPackSerials.Contains(ev.Item.Serial))
                {
                    // 删除医疗包（玩家不会得到医疗包）
                    var destroyMethod = ev.Item.GetType().GetMethod("Destroy", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                    if (destroyMethod != null)
                    {
                        destroyMethod.Invoke(ev.Item, null);
                    }
                    
                    // 从记录中移除
                    specialMedicalPackSerials.Remove(ev.Item.Serial);
                    specialMedicalPackPositions.Remove(ev.Item.Serial);
                    
                    // 触发随机效果
                    ApplySpecialMedicalPackEffect(ev.Player);
                    return;
                }

            // SCP-181幸运拾取机制（拾取完成后触发，覆盖更多拾取场景）
            if (ev.Player != null && IsScp181(ev.Player))
            {
                HandleScp181LuckyPickupAfterPickup(ev.Player, ev.Item);
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[特殊医疗包] 拾取处理失败: {ex.Message}");
            }
        }

        // SCP-999和SCP-CNX禁止丢弃物品事件处理器
        private void OnPlayerDroppingItem(PlayerDroppingItemEventArgs ev)
        {
            try
            {
                if (ev.Player == null || ev.Item == null) return;

                // 友利奈绪物品丢弃限制
                if (yuriNaoPlayerIds.Contains(ev.Player.PlayerId))
                {
                    ev.IsAllowed = false;
                    ev.Player.SendHint("友利奈绪无法丢弃物品", 2f);
                    return;
                }

                // 检查是否是SCP-999丢弃物品
                if (IsScp999(ev.Player))
                {
                    // 禁止SCP-999丢弃任何物品
                    ev.IsAllowed = false;
                    ev.Player.SendHint("SCP-999无法丢弃物品", 2f);
                    return;
                }

                // 检查是否是SCP-CNX丢弃物品
                if (IsCnx(ev.Player))
                {
                    // 禁止SCP-CNX丢弃任何物品
                    ev.IsAllowed = false;
                    ev.Player.SendHint("SCP-CNX无法丢弃物品", 2f);
                    return;
                }
                
                // 检查是否是SCP-520丢弃硬币
                if (IsScp520(ev.Player) && ev.Item.Type == ItemType.Coin)
                {
                    // 阻止丢弃硬币
                    ev.IsAllowed = false;
                    
                    // 处理羁绊选择（只有选择成功才删除硬币）
                    HandleScp520CoinDrop(ev.Player);
                    return;
                }
                
                // 检查是否是小偷丢弃硬币
                if (IsThief(ev.Player) && ev.Item.Type == ItemType.Coin)
                {
                    // 禁止小偷丢弃硬币
                    ev.IsAllowed = false;
                    ShowThiefHint(ev.Player, "bro以为丢了硬币就能复活浮木", 2f);
                    return;
                }

                // 检查是否是驯龙高手丢弃硬币
                if (IsDragonMaster(ev.Player) && ev.Item.Type == ItemType.Coin)
                {
                    // 阻止丢弃硬币
                    ev.IsAllowed = false;
                    
                    // 处理召唤无牙仔（只有召唤成功才删除硬币）
                    HandleDragonMasterCoinDrop(ev.Player);
                    return;
                }
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }

        
        // 处理12倍SCP-500拾取尝试
        private void HandleGiantScp500PickupAttempt(Player player, object pickup, PlayerPickingUpItemEventArgs ev)
        {
            try
            {
                if (player == null || pickup == null) return;
                
                // 检查物品类型是否为SCP-500 - 尝试多种属性名称
                ItemType? itemType = null;
                
                // 方法1: 尝试ItemType属性
                var itemTypeProp = pickup.GetType().GetProperty("ItemType");
                if (itemTypeProp != null)
                {
                    itemType = itemTypeProp.GetValue(pickup) as ItemType?;
                }
                
                // 方法2: 尝试Type属性
                if (itemType == null)
                {
                    var typeProp = pickup.GetType().GetProperty("Type");
                    if (typeProp != null)
                    {
                        itemType = typeProp.GetValue(pickup) as ItemType?;
                    }
                }
                
                if (itemType != ItemType.SCP500) return;
                
                // 检查物品序列号是否在SCP-500列表中
                var serialProp = pickup.GetType().GetProperty("Serial");
                if (serialProp != null)
                {
                    var serial = serialProp.GetValue(pickup);
                    if (serial is ushort serialValue)
                    {
                        if (groundViagraSerials.Contains(serialValue))
                        {
                            // 这是地上的12倍SCP-500，参考SCP-1853流程
                            
                            // 检查玩家拾取次数
                            if (!giantScp500PickupCount.ContainsKey(player.PlayerId))
                                giantScp500PickupCount[player.PlayerId] = 0;
                            
                            // 阻止拾取，但给玩家奖励物品（如果还有次数）
                            ev.IsAllowed = false;
                            
                            // 增加计数
                            giantScp500PickupCount[player.PlayerId]++;
                            var pickupCount = giantScp500PickupCount[player.PlayerId];
                            
                            // 延迟给玩家奖励物品
                            MEC.Timing.CallDelayed(0.1f, () =>
                            {
                                try
                                {
                                    // 根据拾取次数给予不同物品
                                    if (pickupCount <= 3)
                                    {
                                        switch (pickupCount)
                                        {
                                            case 1:
                                                // 第一次：除枪械外的随机物品
                                                var randomItem = GetRandomNonWeaponItem();
                                                player.AddItem(randomItem);
                                                player.SendHint($"抽取次数(1/3) - 获得{GetItemDisplayName(randomItem)}", 3f);
                                                break;
                                                
                                            case 2:
                                                // 第二次：伟哥
                                                GiveViagraToPlayer(player);
                                                player.SendHint("抽取次数(2/3) - 获得伟哥", 3f);
                                                break;
                                                
                                            case 3:
                                                // 第三次：50%伟哥，50%除枪械外其他物品
                                                if (UnityEngine.Random.Range(0f, 100f) < 50f)
                                                {
                                                    GiveViagraToPlayer(player);
                                                    player.SendHint("抽取次数(3/3) - 获得伟哥", 3f);
                                                }
                                                else
                                                {
                                                    var randomItem3 = GetRandomNonWeaponItem();
                                                    player.AddItem(randomItem3);
                                                    player.SendHint($"抽取次数(3/3) - 获得{GetItemDisplayName(randomItem3)}", 3f);
                                                }
                                                break;
                                        }
                                    }
                                    else
                                    {
                                        // 超过3次，不给物品但提示
                                        player.SendHint("剩余部分留给其他有需要的人吧", 2f);
                                    }
                                    
                                    // 删除原来的物品
                                    if (pickup != null)
                                    {
                                        var destroyMethod = pickup.GetType().GetMethod("Destroy", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                        if (destroyMethod != null)
                                        {
                                            destroyMethod.Invoke(pickup, null);
                                        }
                                    }
                                    
                                    // 立即在原地重新生成SCP-500
                                    MEC.Timing.CallDelayed(0.05f, () =>
                                    {
                                        try
                                        {
                                            var classDRooms = Room.Get(MapGeneration.RoomName.LczClassDSpawn);
                                            var classDRoom = classDRooms?.FirstOrDefault();
                                            if (classDRoom != null)
                                            {
                                                var position = classDRoom.Position + new Vector3(0f, 1f, 0f);
                                                var giantScale = new Vector3(12f, 12f, 12f);
                                                var newPickup = Pickup.Create(ItemType.SCP500, position, Quaternion.identity, giantScale);
                                                if (newPickup != null)
                                                {
                                                    newPickup.Spawn();
                                                    
                                                    // 记录新SCP-500的序列号
                                                    var newSerialProp = newPickup.GetType().GetProperty("Serial");
                                                    if (newSerialProp != null)
                                                    {
                                                        var newSerial = newSerialProp.GetValue(newPickup);
                                                        if (newSerial is ushort newSerialValue)
                                                        {
                                                            groundViagraSerials.Add(newSerialValue);
                                                        }
                                                    }
                                                }
                                            }
                                        }
                                        catch (System.Exception ex2)
                                        {
                                            // 静默处理重新生成失败
                                        }
                                    });
                                }
                                catch (System.Exception ex1)
                                {
                                    // 静默处理拾取逻辑失败
                                }
                            });
                            
                            return;
                        }
                        else
                        {
                            // 序列号不在特殊列表中，允许正常拾取
                        }
                    }
                    else
                    {
                        // 序列号不是ushort类型
                    }
                }
                else
                {
                    // 没有Serial属性
                }
                
                // 未识别为特殊SCP-500，允许正常拾取
            }
            catch (System.Exception ex)
            {
                // 静默处理拾取尝试失败
            }
        }
        
        
        // 获取除枪械外的随机物品（限制钥匙卡范围）
        private ItemType GetRandomNonWeaponItem()
        {
            var nonWeaponItems = new ItemType[]
            {
                ItemType.Flashlight,
                ItemType.Medkit,
                ItemType.Painkillers,
                ItemType.Adrenaline,
                ItemType.SCP500,
                ItemType.SCP207,
                ItemType.SCP1853,
                ItemType.KeycardJanitor,
                ItemType.KeycardScientist,
                ItemType.KeycardZoneManager,
                ItemType.KeycardResearchCoordinator,
                ItemType.Radio,
                ItemType.SCP018,
                ItemType.SCP244a,
                ItemType.SCP1576,
                ItemType.SCP1853,
                ItemType.SCP330
            };
            
            return nonWeaponItems[UnityEngine.Random.Range(0, nonWeaponItems.Length)];
        }
        
        // 获取物品显示名称
        private string GetItemDisplayName(ItemType itemType)
        {
            switch (itemType)
            {
                case ItemType.Flashlight: return "手电筒";
                case ItemType.Medkit: return "医疗包";
                case ItemType.Painkillers: return "止痛药";
                case ItemType.Adrenaline: return "肾上腺素";
                case ItemType.SCP500: return "SCP-500";
                case ItemType.SCP207: return "SCP-207";
                case ItemType.SCP018: return "SCP-018";
                case ItemType.SCP244a: return "SCP-244a";
                case ItemType.SCP1853: return "SCP-1853";
                case ItemType.KeycardJanitor: return "清洁工钥匙卡";
                case ItemType.KeycardScientist: return "科学家钥匙卡";
                case ItemType.KeycardZoneManager: return "区域总监钥匙卡";
                case ItemType.KeycardResearchCoordinator: return "研究主管钥匙卡";
                case ItemType.KeycardGuard: return "设施警卫钥匙卡";
                case ItemType.KeycardFacilityManager: return "设施主管钥匙卡";
                case ItemType.Radio: return "对讲机";
                case ItemType.Ammo9x19: return "9x19子弹";
                case ItemType.Ammo12gauge: return "12号霰弹";
                case ItemType.Ammo44cal: return ".44口径子弹";
                case ItemType.Ammo556x45: return "5.56x45子弹";
                case ItemType.Ammo762x39: return "7.62x39子弹";
                default: return itemType.ToString();
            }
        }

        private bool IsMedical(ItemType itemType)
        {
            return itemType == ItemType.Medkit
                || itemType == ItemType.Painkillers
                || itemType == ItemType.Adrenaline
                || itemType == ItemType.SCP500;
        }

        private bool IsAmmo(ItemType itemType)
        {
            return itemType == ItemType.Ammo9x19
                || itemType == ItemType.Ammo556x45
                || itemType == ItemType.Ammo762x39
                || itemType == ItemType.Ammo12gauge
                || itemType == ItemType.Ammo44cal;
        }

        private bool IsWeapon(ItemType itemType)
        {
            return itemType == ItemType.GunCOM15
                || itemType == ItemType.GunE11SR
                || itemType == ItemType.GunAK
                || itemType == ItemType.GunRevolver
                || itemType == ItemType.GunShotgun
                || itemType == ItemType.GunCrossvec
                || itemType == ItemType.GunLogicer
                || itemType == ItemType.GunFSP9
                || itemType == ItemType.GunCom45
                || itemType == ItemType.GunFRMG0
                || itemType == ItemType.GunA7;
        }

        private void OnRoundStarted()
        {
            try
            {
                // 停止游戏开始前的持续欢迎hint
                StopPreRoundWelcomeHint();
                
                // 生成超大物品
                SpawnGiantItems();
                
                // 生成特殊医疗包
                SpawnSpecialMedicalPacks();
                
                // 发送欢迎公告和新手指引公告
                SendWelcomeAndNewbieAnnouncements();
                
                // 启动定期提示系统
                StartPeriodicTipsForRound();
                
                // 启动教程角色独立阵营检查系统
                StartTutorialFactionCheck();
                
                // 延迟2秒后发放等级补偿（仅D级人员和科学家）
                Timing.CallDelayed(2f, () => {
                    try
                    {
                        GiveLevelRewards();
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[等级补偿] 回合开始时发放补偿失败: {ex.Message}");
                    }
                });

                // 启动角色分配检测系统（2秒内持续检查）
                StartRoleAssignmentDetection();

                // 启动随机锁门系统
                StartRandomDoorLockSystem();
                
                // 延迟2秒后随机选择小偷（等待角色分配完成）
                Timing.CallDelayed(1f, () =>
                {
                    try
                    {
                        SelectRandomThief();
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[小偷] 随机选择失败: {ex.Message}");
                    }
                });
                
                // 延迟3秒后随机选择SCP-520（等待角色分配完成）
                Timing.CallDelayed(3f, () =>
                {
                    try
                    {
                        SelectRandomScp520();
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[SCP-520] 随机选择失败: {ex.Message}");
                    }
                });
                
            // 延迟4秒后随机选择驯龙高手（等待角色分配完成，需要人数≥8）
            Timing.CallDelayed(4f, () =>
        {
            try
            {
                        SelectRandomDragonMaster();
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[驯龙高手] 随机选择失败: {ex.Message}");
                    }
                });

                // 延迟2秒后随机选择一名科学家变为友利奈绪（需要人数≥6）
                Timing.CallDelayed(2f, () =>
                {
                    try
                    {
                        // 检查在线玩家数量
                        int playerCount = Player.List.Count(p => p != null && p.IsAlive);

                        if (playerCount < 6)
                        {
                            LabApi.Features.Console.Logger.Info($"[友利奈绪] 玩家人数不足({playerCount}/6)，取消友利奈绪分配");
                            return;
                        }

                        var scientists = Player.List.Where(p => p.Role == RoleTypeId.Scientist).ToList();
                        if (scientists.Count > 0)
                        {
                            var random = new System.Random();
                            var chosen = scientists[random.Next(scientists.Count)];

                            LabApi.Features.Console.Logger.Info($"[友利奈绪] 玩家人数: {playerCount}, 开始分配友利奈绪给 {chosen.Nickname}");

                            // 先处死
                            chosen.Kill("你被选为<color=#FF0000>友利奈绪</color>");

                            // 1秒后分配角色
                            Timing.CallDelayed(1f, () =>
                            {
                                AssignYuriNao(chosen);
                            });
                        }
            }
            catch (System.Exception ex)
            {
                        LabApi.Features.Console.Logger.Error($"[友利奈绪] 开局分配失败: {ex.Message}");
            }
                });
            }
            catch { }
        }

        // 回合结束处理
        private void OnRoundEnded()
        {
            try
            {
                // 清理小偷数据
                thiefPlayerIds.Clear();
                stolenItems.Clear();
                
                // 清理小偷HSM hint
                foreach (var kvp in thiefHints.ToList())
                    {
                        try
                        {
                        var hint = kvp.Value;
                        if (hint != null && playerDisplays.ContainsKey(kvp.Key))
                        {
                            var playerDisplay = playerDisplays[kvp.Key];
                            if (playerDisplay != null)
                            {
                                playerDisplay.RemoveHint(hint);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[小偷Hint] 清理hint失败: {ex.Message}");
                    }
                }
                thiefHints.Clear();
                
                // 清理SCP-520数据
                scp520PlayerIds.Clear();
                scp520Bonds.Clear();
                bondToScp520.Clear();
                scp520RewardTimers.Clear();
                
                // 停止SCP-520协程
                foreach (var coroutine in scp520Coroutines.Values)
                {
                    Timing.KillCoroutines(coroutine);
                }
                scp520Coroutines.Clear();
                
                // 清理SCP-520 HSM hint
                foreach (var kvp in scp520Hints.ToList())
                {
                    try
                    {
                        var hint = kvp.Value;
                        if (hint != null && playerDisplays.ContainsKey(kvp.Key))
                        {
                            var playerDisplay = playerDisplays[kvp.Key];
                            if (playerDisplay != null)
                            {
                                playerDisplay.RemoveHint(hint);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[SCP-520 Hint] 清理hint失败: {ex.Message}");
                    }
                }
                scp520Hints.Clear();
                
                // 清理驯龙高手数据
                dragonMasterPlayerIds.Clear();
                toothlessPlayerIds.Clear();
                dragonMasterCooldowns.Clear();
                
                LabApi.Features.Console.Logger.Info("[小偷] 回合结束，清理小偷数据");
                LabApi.Features.Console.Logger.Info("[SCP-520] 回合结束，清理SCP-520数据");
                LabApi.Features.Console.Logger.Info("[驯龙高手] 回合结束，清理驯龙高手数据");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[小偷] 回合结束处理失败: {ex.Message}");
            }
        }

        // 角色分配检测系统
        private void StartRoleAssignmentDetection()
        {
            Timing.RunCoroutine(RoleAssignmentDetectionCoroutine(), "RoleAssignmentDetection");
        }

        private IEnumerator<float> RoleAssignmentDetectionCoroutine()
        {
            float startTime = UnityEngine.Time.time;
            float maxDuration = 2f; // 2秒内持续检查

            bool scp181Assigned = false;
            bool cnxAssigned = false;
            bool scp999Assigned = false;

            while (UnityEngine.Time.time - startTime < maxDuration)
                {
                    try
                    {
                        // 获取所有玩家
                var listProp = typeof(Player).GetProperty("List");
                    if (listProp == null) break;
                var all = listProp.GetValue(null) as System.Collections.IEnumerable;

                        var dClassCandidates = new List<Player>();
                        var scpCandidates = new List<Player>();
                    var guardCandidates = new List<Player>();
                    int totalPlayerCount = 0;
                        
                foreach (var obj in all)
                {
                    var p = obj as Player;
                    if (p == null) continue;

                    try
                    {
                            if (p.IsAlive) totalPlayerCount++;

                                // 收集D级人员候选者
                        if (p.Role == RoleTypeId.ClassD)
                                    dClassCandidates.Add(p);
                                // 收集所有SCP角色候选者
                                else if (IsScpRole(p.Role))
                                    scpCandidates.Add(p);
                            // 收集设施警卫候选者
                            else if (p.Role == RoleTypeId.FacilityGuard)
                                guardCandidates.Add(p);
                    }
                    catch { }
                }
                        
                    // SCP-181分配（一旦发现D级人员立即分配）
                    if (!scp181Assigned && dClassCandidates.Count > 0)
                        {
                            var scp181Chosen = dClassCandidates[new System.Random().Next(dClassCandidates.Count)];
                            AssignScp181(scp181Chosen);
                        scp181Assigned = true;
                        LabApi.Features.Console.Logger.Info($"[角色分配] SCP-181已分配: {scp181Chosen.Nickname}");
                        }
                        
                    // SCP-CN-X分配（50%概率，一旦发现SCP角色立即分配，但需要人数>=8）
                    if (!cnxAssigned && scpCandidates.Count > 0 && totalPlayerCount >= 8)
                        {
                            var random = new System.Random();
                            if (random.NextDouble() < 0.5) // 50%概率
                            {
                                var cnxChosen = scpCandidates[random.Next(scpCandidates.Count)];
                                AssignCnx(cnxChosen);
                            cnxAssigned = true;
                            LabApi.Features.Console.Logger.Info($"[角色分配] SCP-CN-X已分配: {cnxChosen.Nickname}");
                        }
                    }

                    // SCP-999分配（人数>=5且有设施警卫时立即分配）
                    if (!scp999Assigned && guardCandidates.Count > 0 && totalPlayerCount >= 5)
                    {
                        var scp999Chosen = guardCandidates[new System.Random().Next(guardCandidates.Count)];
                        AssignScp999(scp999Chosen);
                        scp999Assigned = true;
                        LabApi.Features.Console.Logger.Info($"[角色分配] SCP-999已分配: {scp999Chosen.Nickname}");
                    }

                    // 如果所有角色都已分配，提前退出
                    if (scp181Assigned && cnxAssigned && scp999Assigned)
                    {
                        LabApi.Features.Console.Logger.Info($"[角色分配] 所有角色分配完成，提前退出检测");
                        break;
                    }
                }
                catch (System.Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[角色分配] 检测过程中出错: {ex.Message}");
                }

                yield return Timing.WaitForSeconds(0.1f); // 每0.1秒检查一次
            }

            LabApi.Features.Console.Logger.Info($"[角色分配] 角色分配检测完成");
        }

        // 检查是否为SCP角色
        private bool IsScpRole(RoleTypeId role)
        {
            return role == RoleTypeId.Scp173 ||
                   role == RoleTypeId.Scp096 ||
                   role == RoleTypeId.Scp049 ||
                   role == RoleTypeId.Scp079 ||
                   role == RoleTypeId.Scp106 ||
                   role == RoleTypeId.Scp939 ||
                   role == RoleTypeId.Scp3114;
        }
        
        // 海豹突击队系统
        private bool IsSealTeamMember(Player player)
        {
            return player != null && sealTeamMemberIds.Contains(player.PlayerId);
        }
        
        private bool IsSealTeamLeader(Player player)
        {
            return player != null && sealTeamLeaderIds.Contains(player.PlayerId);
        }
        
        private bool IsSealTeamMemberOrLeader(Player player)
        {
            return IsSealTeamMember(player) || IsSealTeamLeader(player);
        }
        
        private void AssignSealTeamMember(Player player)
        {
            if (player == null) return;
            
            try
            {
                // 切换为混沌分裂者掠夺者角色
                player.SetRole(RoleTypeId.ChaosRifleman, RoleChangeReason.Respawn, RoleSpawnFlags.All);
                
                // 记录为海豹突击队队员
                sealTeamMemberIds.Add(player.PlayerId);
                
                // 设置血量120
                player.MaxHealth = 120f;
                player.Health = 120f;
                
                // 清理背包并发放物品
                TryClearInventory(player);
                player.AddItem(ItemType.GunShotgun, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.KeycardChaosInsurgency, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.Adrenaline, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.Medkit, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.SCP500, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.ArmorHeavy, InventorySystem.Items.ItemAddReason.AdminCommand);
                
            // 给予弹药
            player.AddAmmo(ItemType.Ammo12gauge, 50);
            
            // 设置称号
            player.GroupName = "海豹突击队队员";
            player.GroupColor = "blue";
            
            // 开局提示
                player.SendHint("\n \n \n \n \n \n \n \n \n \n \n \n \n \n \n <size=25>你是海豹突击队队员，靠近队友们即可恢复血量与增加移速，协助<color=green>混沌分裂者</color>获得胜利！</size>", 80f);
            }
            catch (System.Exception ex)
            {
            }
        }
        
        private void AssignSealTeamLeader(Player player)
        {
            if (player == null) return;
            
            try
            {
                // 切换为混沌分裂者压制者角色
                player.SetRole(RoleTypeId.ChaosMarauder, RoleChangeReason.Respawn, RoleSpawnFlags.All);
                
                // 记录为海豹突击队队长
                sealTeamLeaderIds.Add(player.PlayerId);
                
                // 设置血量180
                player.MaxHealth = 180f;
                player.Health = 180f;
                
                // 清理背包并发放物品
                TryClearInventory(player);
                player.AddItem(ItemType.GunE11SR, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.KeycardFacilityManager, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.Adrenaline, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.SCP500, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.SCP500, InventorySystem.Items.ItemAddReason.AdminCommand);
                player.AddItem(ItemType.Adrenaline, InventorySystem.Items.ItemAddReason.AdminCommand);
            player.AddItem(ItemType.ArmorHeavy, InventorySystem.Items.ItemAddReason.AdminCommand);
            
            // 设置称号
            player.GroupName = "海豹突击队队长";
            player.GroupColor = "cyan";
            
            // 开局提示
                player.SendHint("\n \n \n \n \n \n \n \n \n \n \n \n \n \n \n <size=25>你是海豹突击队队长，靠近队员们即可恢复血量与增加移速，指挥队员们协助<color=green>混沌分裂者</color>获得胜利！</color></size>", 80f);
            }
            catch (System.Exception ex)
            {
            }
        }
        
        private void StartSealTeamHealSystem()
        {
            // 停止旧的协程（如果存在）
            Timing.KillCoroutines("SealTeamHealCoroutine");
            // 启动新的协程
                sealTeamHealCoroutineRunning = true;
            Timing.RunCoroutine(SealTeamHealCoroutine(), "SealTeamHealCoroutine");
        }

        private void StartScp999HealSystem()
        {
            // 停止旧的协程（如果存在）
            Timing.KillCoroutines("Scp999HealCoroutine");
            // 启动新的协程
            Timing.RunCoroutine(Scp999HealCoroutine(), "Scp999HealCoroutine");
        }

        private IEnumerator<float> Scp999HealCoroutine()
        {
            while (true)
            {
                yield return Timing.WaitForSeconds(1f); // 每1秒运行一次

                try
                {
                    // 检查是否还有SCP-999玩家，如果没有则停止协程
                    if (scp999PlayerIds.Count == 0)
                    {
                        break; // 退出协程
                    }

                    foreach (var scp999PlayerId in scp999PlayerIds.ToList())
                    {
                        var scp999Player = Player.Get(scp999PlayerId);
                        if (scp999Player != null && scp999Player.IsAlive)
                        {
                            // SCP-999每秒恢复5HP
                            if (scp999Player.Health < scp999Player.MaxHealth)
                            {
                                scp999Player.Health = Math.Min(scp999Player.Health + 5f, scp999Player.MaxHealth);
                            }

                            // 治疗附近玩家（3格距离内）
                            foreach (var otherPlayer in Player.List)
                            {
                                if (otherPlayer != null && otherPlayer.IsAlive && otherPlayer != scp999Player)
                                {
                                    float distance = Vector3.Distance(scp999Player.Position, otherPlayer.Position);
                                    if (distance <= 3f)
                                    {
                                        // 附近玩家每秒恢复1HP
                                        if (otherPlayer.Health < otherPlayer.MaxHealth)
                                        {
                                            otherPlayer.Health = Math.Min(otherPlayer.Health + 1f, otherPlayer.MaxHealth);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    // 静默处理异常
                }
            }
        }
        
        // 处理海豹突击队生成逻辑
        private void ProcessSealTeamSpawn(bool isForced)
        {
            if (isSealTeamSpawnInProgress) 
            {
                return;
            }
            
            isSealTeamSpawnInProgress = true;
            
            try
            {
                if (isForced)
                {
                    // HB命令强制刷新：从所有存活玩家中选择
                    var allAlivePlayers = Player.List.Where(p => p != null && p.IsAlive && p.Role != RoleTypeId.Tutorial).ToList();
                    
                    if (allAlivePlayers.Count == 0)
                    {
                        return;
                    }
                    
                    // 选择最多5名玩家
                    var maxPlayers = Mathf.Min(5, allAlivePlayers.Count);
                    var selectedPlayers = allAlivePlayers.OrderBy(x => UnityEngine.Random.value).Take(maxPlayers).ToList();
                    
                    ConvertPlayersToSealTeam(selectedPlayers, true); // 强制刷新先处死
                }
                else
                {
                    // 正常刷新：从刚复活的CI玩家中选择
                    var availableCiPlayers = new List<Player>();
                    foreach (var playerId in recentlyRevivedCiPlayers)
                    {
                        var player = Player.Get(playerId);
                        if (player != null && player.IsAlive && 
                            (player.Role == RoleTypeId.ChaosConscript || 
                             player.Role == RoleTypeId.ChaosRifleman || 
                             player.Role == RoleTypeId.ChaosMarauder))
                        {
                            availableCiPlayers.Add(player);
                        }
                    }
                    
                    // 如果刚复活的CI玩家不足，执行A计划
                    if (availableCiPlayers.Count < 5)
                    {
                        ExecutePlanA(availableCiPlayers, isForced);
                    }
                    else
                    {
                        // 从刚复活的CI玩家中选择5名
                        var selectedPlayers = availableCiPlayers.OrderBy(x => UnityEngine.Random.value).Take(5).ToList();
                        ConvertPlayersToSealTeam(selectedPlayers, false); // 正常刷新直接转换
                    }
                    
                    // 清空刚复活的CI玩家列表
                    recentlyRevivedCiPlayers.Clear();
                }
            }
            catch (System.Exception ex)
            {
            }
            finally
            {
                isSealTeamSpawnInProgress = false;
            }
        }
        
        // 执行A计划：根据观察者数量或刚复活的CI玩家数量决定刷新数量
        private void ExecutePlanA(List<Player> availableCiPlayers, bool isForced)
        {
            try
            {
                // 获取观察者数量
                var observerCount = Player.List.Count(p => p != null && p.Role == RoleTypeId.Tutorial);
                
                // 计算需要的海豹突击队数量（至少1名，最多5名）
                var neededCount = Mathf.Max(1, Mathf.Min(5, observerCount + availableCiPlayers.Count));
                
                // 只从刚复活的CI玩家中选择，不补充其他玩家
                var selectedPlayers = availableCiPlayers.Take(neededCount).ToList();
                
                if (selectedPlayers.Count > 0)
                {
                    ConvertPlayersToSealTeam(selectedPlayers, false); // A计划直接转换，不处死
                }
                else
                {
                }
            }
            catch (System.Exception ex)
            {
            }
        }
        
        // 转换玩家为海豹突击队
        private void ConvertPlayersToSealTeam(List<Player> players, bool shouldKillFirst = false)
        {
            if (players == null || players.Count == 0) return;
            
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                if (player != null)
                {
                    if (shouldKillFirst)
                    {
                        // 先处死玩家（用于HB命令）
                        player.Kill("管理员强制刷新为海豹突击队");
                        
                        // 延迟转换，确保处死完成
                        MEC.Timing.CallDelayed(1f + (i * 0.5f), () =>
                        {
                            try
                            {
                                if (player != null && player.IsAlive)
                                {
                                    if (i == 0)
                                    {
                                        // 第一个玩家始终转换为队长
                                        AssignSealTeamLeader(player);
                                    }
                                    else
                                    {
                                        // 其他玩家转换为队员
                                        AssignSealTeamMember(player);
                                    }
                                }
                            }
                            catch (System.Exception ex)
                            {
                            }
                        });
                    }
                    else
                    {
                        // 直接转换角色（用于A计划）
                        try
                        {
                            if (i == 0)
                            {
                                // 第一个玩家始终转换为队长
                                AssignSealTeamLeader(player);
                            }
                            else
                            {
                                // 其他玩家转换为队员
                                AssignSealTeamMember(player);
                            }
                        }
                        catch (System.Exception ex)
                        {
                        }
                    }
                }
            }
            
            if (shouldKillFirst)
            {
            }
            else
            {
            }
        }
        
        private IEnumerator<float> SealTeamHealCoroutine()
        {
            while (sealTeamHealCoroutineRunning)
            {
                try
                {
                    // 检查是否还有海豹突击队成员，如果没有则停止协程
                    if (sealTeamMemberIds.Count == 0 && sealTeamLeaderIds.Count == 0)
                    {
                        sealTeamHealCoroutineRunning = false;
                        break; // 退出协程
                    }

                    // 查找所有海豹突击队成员和队长
                    var sealTeamPlayers = new List<Player>();
                    
                    foreach (var playerId in sealTeamMemberIds)
                    {
                        var player = Player.Get(playerId);
                        if (player != null && player.IsAlive)
                        {
                            sealTeamPlayers.Add(player);
                        }
                    }
                    
                    foreach (var playerId in sealTeamLeaderIds)
                    {
                        var player = Player.Get(playerId);
                        if (player != null && player.IsAlive)
                        {
                            sealTeamPlayers.Add(player);
                        }
                    }
                    
                    // 为每个海豹突击队成员检查附近队友
                    foreach (var player in sealTeamPlayers)
                    {
                        if (player == null || !player.IsAlive) continue;
                        
                        var playerPosition = player.Position;
                        bool hasNearbyTeammate = false;
                        
                        // 检查附近是否有其他海豹突击队成员
                        foreach (var teammate in sealTeamPlayers)
                        {
                            if (teammate != null && teammate != player && teammate.IsAlive)
                            {
                                var distance = Vector3.Distance(playerPosition, teammate.Position);
                                if (distance <= 10f) // 10米范围内
                                {
                                    hasNearbyTeammate = true;
                                    break;
                                }
                            }
                        }
                        
                        if (hasNearbyTeammate)
                        {
                            // 恢复血量
                            if (player.Health < player.MaxHealth)
                            {
                                player.Health = Mathf.Min(player.Health + 3f, player.MaxHealth);
                            }
                            
                            // 增加移速 (movement boost x20)
                            if (player.TryGetEffect("MovementBoost", out var movementEffect))
                            {
                                player.EnableEffect(movementEffect, (byte)20, 1.5f, true);
                            }
                            
                            // 提示已删除，保留治疗功能
                        }
                    }
                }
                catch (System.Exception ex)
                {
                }
                
                yield return MEC.Timing.WaitForSeconds(1f); // 每秒检查一次
            }
        }
        
        // 获取玩家阵营
        private string GetPlayerTeam(RoleTypeId role)
        {
            switch (role)
            {
                case RoleTypeId.ClassD:
                    return "D级人员";
                case RoleTypeId.Scientist:
                    return "科学家";
                case RoleTypeId.FacilityGuard:
                case RoleTypeId.NtfCaptain:
                case RoleTypeId.NtfSergeant:
                case RoleTypeId.NtfSpecialist:
                case RoleTypeId.NtfPrivate:
                    return "九尾狐";
                case RoleTypeId.ChaosConscript:
                case RoleTypeId.ChaosRifleman:
                case RoleTypeId.ChaosRepressor:
                case RoleTypeId.ChaosMarauder:
                    return "混沌分裂者";
                case RoleTypeId.Scp173:
                case RoleTypeId.Scp096:
                case RoleTypeId.Scp049:
                case RoleTypeId.Scp079:
                case RoleTypeId.Scp106:
                case RoleTypeId.Scp939:
                case RoleTypeId.Scp3114:
                    return "SCP";
                case RoleTypeId.Tutorial:
                    return "教程";
                default:
                    return "未知";
            }
        }

        private void TryCancel(CommandExecutingEventArgs ev)
        {
            try
            {
                var prop = ev.GetType().GetProperty("IsAllowed");
                if (prop != null && prop.CanWrite)
                {
                    prop.SetValue(ev, false, null);
                }
            }
            catch { }
        }

        // SCP-181开门事件处理
        private void OnPlayerInteractingDoor(PlayerInteractingDoorEventArgs ev)
        {
            // 检查是否是随机锁门系统锁定的门
            if (currentlyLockedDoors.Contains(ev.Door))
            {
                // 计算剩余解锁时间
                if (doorUnlockTimes.TryGetValue(ev.Door, out var unlockTime))
                {
                    var remainingTime = Mathf.Max(0, unlockTime - UnityEngine.Time.time);
                    if (remainingTime > 0)
                    {
                        ev.IsAllowed = false;
                        ev.Player.SendHint($"此门暂时故障，还有{remainingTime:F0}秒修复完成", 2f);
                        return;
                    }
                }
            }

            // SCP-CN-X 无法主动打开914大门
            if (IsCnx(ev.Player) && IsScp914Door(ev.Door))
            {
                ev.IsAllowed = false;
                ev.Player.SendHint("你无法打开SCP-914的大门", 2f);
                return;
            }

            // SCP-181特殊能力
            if (!IsScp181(ev.Player)) return;

            // 检查玩家是否能正常开门
            if (!ev.CanOpen && IsDoorLocked(ev.Door))
            {
                // 只有在玩家无法正常开门且门需要权限卡时才触发SCP-181能力
                var random = new System.Random();
                if (random.NextDouble() < 0.3) // 30%概率
                {
                    // 检查是否是特殊房间
                    if (IsSpecialRoom(ev.Door))
                    {
                        // 特殊房间无法开启
                        ev.Player.SendHint("门后是特殊房间，这里的锁被O5会议强加密，不会出现任何意外", 3f);
                        ev.IsAllowed = false;
                    }
                    else
                    {
                        // 普通房间可以开启 - 使用bypass机制
                        ev.Player.SendHint("Cassie不小心将此门打开了", 2f);
                        ev.IsAllowed = true;
                        
                        // 使用主线程安全的延迟强制开门
                        Timing.CallDelayed(0.1f, () =>
                        {
                            try
                            {
                                // 临时解锁门
                                var wasLocked = ev.Door.IsLocked;
                                ev.Door.IsLocked = false;
                                
                                // 切换门状态
                                ev.Door.IsOpened = !ev.Door.IsOpened;
                                
                                // 恢复锁定状态（如果原本是锁定的）
                                if (wasLocked)
                                {
                                    Timing.CallDelayed(0.5f, () =>
                                    {
                                        try { ev.Door.IsLocked = true; } catch { }
                                    });
                                }
                            }
                            catch { }
                        });
                    }
                }
                else
                {
                    // 概率失败
                    ev.Player.SendHint("这是一道锁", 2f);
                    ev.IsAllowed = false;
                }
            }
            // 如果玩家能正常开门，不进行任何处理，让系统正常开门
        }

        private bool IsDoorLocked(Door door)
        {
            if (door == null) return false;
            
            try
            {
                // 检查门是否需要权限卡
                // 只有真正需要权限卡的门才触发SCP-181的特殊能力
                return door.Permissions != DoorPermissionFlags.None;
            }
            catch
            {
                // 如果无法检查权限，默认认为不需要权限卡（避免对普通门触发）
                return false;
            }
        }

        private bool IsSpecialRoom(Door door)
        {
            if (door == null) return false;
            
            try
            {
                // 检查门是否属于特殊房间（如SCP收容室、O5办公室等）
                // 这里需要根据实际的门类型来判断
                // 由于无法直接访问门的房间信息，这里使用一个简化的判断
                return false; // 暂时返回false，表示所有房间都可以尝试开启
            }
            catch
            {
                return false;
            }
        }

        private bool IsScp914Door(Door door)
        {
            if (door == null) return false;
            
            try
            {
                // 检查是否是SCP-914相关的门
                var doorName = door.NameTag?.ToLower() ?? "";
                var doorString = door.ToString()?.ToLower() ?? "";
                
                // 检查门名称是否包含914相关关键词
                return doorName.Contains("914") || 
                       doorName.Contains("scp914") || 
                       doorString.Contains("914") || 
                       doorString.Contains("scp914");
            }
            catch
            {
                return false;
            }
        }

        // 角色变更事件处理
        private void OnPlayerChangedRole(PlayerChangedRoleEventArgs ev)
        {
            try
            {
            // 检查九尾狐刷新时是否选择SCP-076-2
            if (ev?.NewRole?.RoleTypeId == RoleTypeId.NtfCaptain && ev?.Player != null)
            {
                // 检查场上是否有存活的SCP-076-2，且该玩家本回合未生成过SCP-076
                if (scp076PlayerIds.Count == 0 && !scp076SpawnedThisRound.Contains(ev.Player.PlayerId))
                {
                    // 使用主线程安全的延迟处理
                    Timing.CallDelayed(0.5f, () =>
                    {
                        try
                        {
                            // 100%概率：只要刷九尾狐就生成SCP-076-2（除非场上已有或该玩家已生成过）
                            scp076SpawnedThisRound.Add(ev.Player.PlayerId); // 记录该玩家已生成过SCP-076
                            AssignScp076(ev.Player);
                        }
                        catch (System.Exception ex)
                        {
                        }
                    });
                }
            }

            // 检查是否为混沌分裂者复活，记录刚复活的CI玩家
            if (ev?.NewRole?.RoleTypeId == RoleTypeId.ChaosConscript || ev?.NewRole?.RoleTypeId == RoleTypeId.ChaosRifleman || ev?.NewRole?.RoleTypeId == RoleTypeId.ChaosMarauder)
            {
                // 记录刚复活的CI玩家
                if (ev.Player != null && !recentlyRevivedCiPlayers.Contains(ev.Player.PlayerId))
                {
                    recentlyRevivedCiPlayers.Add(ev.Player.PlayerId);
                    
                    // 延迟2秒后处理海豹突击队生成，给其他CI玩家复活时间
                    MEC.Timing.CallDelayed(2f, () =>
                    {
                        try
                        {
                            // 检查是否已经有海豹突击队生成在进行中
                            if (isSealTeamSpawnInProgress) return;
                            
                            // 检查场上是否有存活的海豹突击队
                            bool hasAliveSealTeam = false;
                            
                            // 检查海豹突击队队员
                            foreach (var memberId in sealTeamMemberIds)
                            {
                                var member = Player.Get(memberId);
                                if (member != null && member.IsAlive)
                                {
                                    hasAliveSealTeam = true;
                                    break;
                                }
                            }
                            
                            // 检查海豹突击队队长
                            if (!hasAliveSealTeam)
                            {
                                foreach (var leaderId in sealTeamLeaderIds)
                                {
                                    var leader = Player.Get(leaderId);
                                    if (leader != null && leader.IsAlive)
                                    {
                                        hasAliveSealTeam = true;
                                        break;
                                    }
                                }
                            }
                            
                            // 如果没有存活的海豹突击队，则刷新
                            if (!hasAliveSealTeam)
                            {
                                ProcessSealTeamSpawn(false); // false表示正常刷新
                            }
                            else
                            {
                            }
                        }
                        catch (System.Exception ex)
                        {
                        }
                    });
                }
            }
            
                // 角色变化时启动等级显示（确保玩家能看到等级信息）
                if (ev?.Player != null && !string.IsNullOrEmpty(ev.Player.UserId))
                {
                    Timing.CallDelayed(1f, () => {
                        try
                        {
                            if (ev.Player != null && ev.Player.IsAlive)
            {
                StartPlayerDisplay(ev.Player);
                                
                                // 启动队友数量显示
                                StartTeammateCountDisplay(ev.Player);
                            }
                        }
                        catch (Exception ex)
                        {
                            LabApi.Features.Console.Logger.Error($"[等级显示] 角色变化时启动等级显示失败: {ex.Message}");
                        }
                    });
            }

            }
            catch (System.Exception ex)
            {
            }
        }

        // 玩家死亡事件处理
        private void OnPlayerDying(PlayerDyingEventArgs ev)
        {
            // 等级系统：击杀经验
            if (ev.Attacker != null && ev.Player != null)
            {
                var attacker = ev.Attacker;
                var victim = ev.Player;
                
                string attackerUserId = attacker.UserId;
                if (!string.IsNullOrEmpty(attackerUserId))
                {
                    // 检查击杀类型并给予经验
                    if (IsScpRole(victim.Role))
                    {
                        // 击杀SCP：EXP+80
                        AddExperience(attacker, 80, "击杀SCP");
                        var attackerData = GetPlayerLevelData(attackerUserId);
                        attackerData.ScpKills++;
                    }
                    else
                    {
                        // 击杀人类：EXP+30
                        AddExperience(attacker, 30, "击杀人类");
                        var attackerData = GetPlayerLevelData(attackerUserId);
                        attackerData.HumanKills++;
                    }
                    
                    // 更新总击杀数
                    var attackerLevelData = GetPlayerLevelData(attackerUserId);
                    attackerLevelData.TotalKills++;
                }
            }
            
            // 清理所有角色的效果和数据
            CleanupPlayerEffects(ev.Player);
            
            // 重置超大物品拾取次数
            if (ev.Player != null)
            {
                giantScp500PickupCount.Remove(ev.Player.PlayerId);
                giantScp1853PickupCount.Remove(ev.Player.PlayerId);
                
                // 停止伟哥提示
                StopViagraHint(ev.Player);
                
                // 海豹突击队数据清理已在CleanupPlayerEffects中处理
            }
        }

        private void CleanupPlayerEffects(Player player)
        {
            if (player == null) return;

            // 清理SCP-181效果
            if (IsScp181(player))
            {
                RemoveScp181Badge(player);
                scp181PlayerIds.Remove(player.PlayerId);
            }

            // 清理SCP-CN-X效果
            if (IsCnx(player))
            {
                RemoveCnxBadge(player);
                cnxPlayerIds.Remove(player.PlayerId);
            }

            // 清理SCP-076-2效果
            if (IsScp076(player))
            {
                RemoveScp076Badge(player);
                scp076PlayerIds.Remove(player.PlayerId); // 恢复正常的ID清理
            }

            // 清理SCP-999效果
            if (IsScp999(player))
            {
                scp999PlayerIds.Remove(player.PlayerId);
                // 恢复体型
                player.Scale = Vector3.one;
                // 重置称号
                player.GroupName = null;
                player.GroupColor = null;
                
                // 如果没有SCP-999玩家了，停止治疗协程
                if (scp999PlayerIds.Count == 0)
                {
                    Timing.KillCoroutines("Scp999HealCoroutine");
                }
            }

            // 清理驯龙高手效果
            if (IsDragonMaster(player))
            {
                dragonMasterPlayerIds.Remove(player.PlayerId);
                // 恢复体型
                player.Scale = Vector3.one;
                // 清理冷却时间
                dragonMasterCooldowns.Remove(player.PlayerId);
                // 重置称号
                player.GroupName = null;
                player.GroupColor = null;
                
                LabApi.Features.Console.Logger.Info($"[驯龙高手] 玩家 {player.Nickname} 死亡，清理驯龙高手身份");
            }

            // 清理无牙仔效果
            if (IsToothless(player))
            {
                toothlessPlayerIds.Remove(player.PlayerId);
                // 恢复体型
                player.Scale = Vector3.one;
                // 重置称号
                player.GroupName = null;
                player.GroupColor = null;
                
                LabApi.Features.Console.Logger.Info($"[无牙仔] 玩家 {player.Nickname} 死亡，清理无牙仔身份");
            }

            // 清理SCP-520效果
            if (IsScp520(player))
            {
                scp520PlayerIds.Remove(player.PlayerId);
                // 恢复体型
                player.Scale = Vector3.one;
                
                // 停止死亡倒计时协程
                StopScp520DeathCountdown(player);
                
                // 处理羁绊关系
                if (scp520Bonds.ContainsKey(player.PlayerId))
                {
                    int bondPlayerId = scp520Bonds[player.PlayerId];
                    var bondPlayer = Player.Get(bondPlayerId);
                    if (bondPlayer != null)
                    {
                        // 羁绊获得30秒肾上腺素和4可乐效果
                        if (bondPlayer.TryGetEffect("Adrenaline", out var adrenalineEffect))
                        {
                            bondPlayer.EnableEffect(adrenalineEffect, 1, 30f, true);
                        }
                        if (bondPlayer.TryGetEffect("Scp207", out var scp207Effect))
                        {
                            bondPlayer.EnableEffect(scp207Effect, 4, 30f, true);
                        }
                        ShowScp520Hint(bondPlayer, "Ta死了……你非常愤怒，想杀了世界上的所有人", 5f);
                    }
                    scp520Bonds.Remove(player.PlayerId);
                    bondToScp520.Remove(bondPlayerId);
                }
                
                // 清理SCP-520 HSM hint
                string userId = player.UserId;
                if (!string.IsNullOrEmpty(userId) && scp520Hints.ContainsKey(userId))
                {
                    try
                    {
                        var hint = scp520Hints[userId];
                        if (hint != null && playerDisplays.ContainsKey(userId))
                        {
                            var playerDisplay = playerDisplays[userId];
                            if (playerDisplay != null)
                            {
                                playerDisplay.RemoveHint(hint);
                            }
                        }
                        scp520Hints.Remove(userId);
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[SCP-520] 清理死亡SCP-520 hint失败: {ex.Message}");
                    }
                }
                
                // 停止协程
                if (!string.IsNullOrEmpty(userId) && scp520Coroutines.ContainsKey(userId))
                {
                    Timing.KillCoroutines(scp520Coroutines[userId]);
                    scp520Coroutines.Remove(userId);
                }
                
                // 清理奖励计时器
                scp520RewardTimers.Remove(player.PlayerId);
                
                // 重置称号
                player.GroupName = null;
                player.GroupColor = null;
                
                LabApi.Features.Console.Logger.Info($"[SCP-520] 玩家 {player.Nickname} 死亡，清理SCP-520身份");
            }

            // 清理友利奈绪效果
            if (IsYuriNao(player))
            {
                CleanupYuriNaoPlayer(player);
            }

            // 清理朱壹效果
            if (IsZhuYi(player))
            {
                zhuYiPlayerIds.Remove(player.PlayerId);
                // 朱壹已经有自己的称号设置，这里不需要额外处理
            }

            // 清理小偷效果
            if (IsThief(player))
            {
                thiefPlayerIds.Remove(player.PlayerId);
                stolenItems.Remove(player.PlayerId);
                
                // 清理小偷HSM hint
                string userId = player.UserId;
                if (!string.IsNullOrEmpty(userId) && thiefHints.ContainsKey(userId))
                    {
                        try
                        {
                        var hint = thiefHints[userId];
                        if (hint != null && playerDisplays.ContainsKey(userId))
                        {
                            var playerDisplay = playerDisplays[userId];
                            if (playerDisplay != null)
                            {
                                playerDisplay.RemoveHint(hint);
                            }
                        }
                        thiefHints.Remove(userId);
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[小偷] 清理死亡小偷hint失败: {ex.Message}");
                    }
                }
                
                // 重置称号
                player.GroupName = null;
                player.GroupColor = null;
                
                LabApi.Features.Console.Logger.Info($"[小偷] 玩家 {player.Nickname} 死亡，清理小偷身份");
            }

            // 清理SCP-520效果
            if (IsScp520(player))
            {
                scp520PlayerIds.Remove(player.PlayerId);
                
                // 停止死亡倒计时协程
                StopScp520DeathCountdown(player);
                
                // 处理羁绊关系
                if (scp520Bonds.ContainsKey(player.PlayerId))
                {
                    int bondPlayerId = scp520Bonds[player.PlayerId];
                    var bondPlayer = Player.Get(bondPlayerId);
                    if (bondPlayer != null)
                    {
                        // 羁绊获得30秒肾上腺素和4可乐效果
                        if (bondPlayer.TryGetEffect("Adrenaline", out var adrenalineEffect))
                        {
                            bondPlayer.EnableEffect(adrenalineEffect, 1, 30f, true);
                        }
                        if (bondPlayer.TryGetEffect("Scp207", out var scp207Effect))
                        {
                            bondPlayer.EnableEffect(scp207Effect, 4, 30f, true);
                        }
                        ShowScp520Hint(bondPlayer, "Ta死了……你非常愤怒，想杀了世界上的所有人", 5f);
                    }
                    scp520Bonds.Remove(player.PlayerId);
                    bondToScp520.Remove(bondPlayerId);
                }
                
                // 清理SCP-520 HSM hint
                string userId = player.UserId;
                if (!string.IsNullOrEmpty(userId) && scp520Hints.ContainsKey(userId))
                {
                    try
                    {
                        var hint = scp520Hints[userId];
                        if (hint != null && playerDisplays.ContainsKey(userId))
                        {
                            var playerDisplay = playerDisplays[userId];
                            if (playerDisplay != null)
                            {
                                playerDisplay.RemoveHint(hint);
                            }
                        }
                        scp520Hints.Remove(userId);
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[SCP-520] 清理死亡SCP-520 hint失败: {ex.Message}");
                    }
                }
                
                // 停止协程
                if (!string.IsNullOrEmpty(userId) && scp520Coroutines.ContainsKey(userId))
                {
                    Timing.KillCoroutines(scp520Coroutines[userId]);
                    scp520Coroutines.Remove(userId);
                }
                
                // 重置称号
                player.GroupName = null;
                player.GroupColor = null;
                
                LabApi.Features.Console.Logger.Info($"[SCP-520] 玩家 {player.Nickname} 死亡，清理SCP-520身份");
            }

            // 清理SCP-999效果
            if (IsScp999(player))
            {
                // 重置称号
                player.GroupName = null;
                player.GroupColor = null;
                scp999PlayerIds.Remove(player.PlayerId);

                // 如果没有SCP-999玩家了，停止治疗协程
                if (scp999PlayerIds.Count == 0)
                {
                    Timing.KillCoroutines("Scp999HealCoroutine");
                }
            }

            // 清理海豹突击队效果
            if (IsSealTeamMember(player) || IsSealTeamLeader(player))
            {
                // 重置称号
                player.GroupName = null;
                player.GroupColor = null;
                
                // 从列表中移除
                sealTeamMemberIds.Remove(player.PlayerId);
                sealTeamLeaderIds.Remove(player.PlayerId);
                
                // 清理刚复活的CI玩家记录
                recentlyRevivedCiPlayers.Remove(player.PlayerId);

                // 如果没有海豹突击队成员了，停止治疗协程
                if (sealTeamMemberIds.Count == 0 && sealTeamLeaderIds.Count == 0)
                {
                    sealTeamHealCoroutineRunning = false;
                    Timing.KillCoroutines("SealTeamHealCoroutine");
                }
            }


            // 清理无牙仔效果
            if (IsToothless(player))
            {
                // 从列表中移除
                toothlessPlayerIds.Remove(player.PlayerId);
                
                // 重置称号
                player.GroupName = null;
                player.GroupColor = null;
                
                LabApi.Features.Console.Logger.Info($"[无牙仔] 玩家 {player.Nickname} 死亡，清理无牙仔身份");
            }
        }

        private void HandleScp999CoinTeleport(Player player)
        {
            if (player == null) return;

            try
            {
                // 获取所有存活的其他玩家（排除自己）
                var otherPlayers = new List<Player>();
                foreach (var otherPlayer in Player.List)
                {
                    if (otherPlayer != null && otherPlayer.IsAlive && otherPlayer != player)
                    {
                        otherPlayers.Add(otherPlayer);
                    }
                }
                
                if (otherPlayers.Count == 0)
                {
                    player.SendHint("没有其他玩家可以传送", 2f);
                    return;
                }

                // 随机选择一个玩家
                var random = new System.Random();
                var randomPlayer = otherPlayers[random.Next(otherPlayers.Count)];
                
                // 传送SCP-999到随机玩家的精确位置
                Vector3 targetPos = randomPlayer.Position;
                
                // 直接传送到精确位置
                player.Position = targetPos;
                
                //player.SendHint($"已传送到 {randomPlayer.Nickname} 的身边", 3f);
                
                // 给目标玩家一个提示
                //randomPlayer.SendHint("SCP-999瞬移到你身边了!", 3f);
                
                // 移除硬币刷新逻辑：SCP-999不需要刷新硬币
            }
            catch (System.Exception ex)
            {
                player.SendHint("传送失败，请重试", 2f);
            }
        }

        // 触发九尾狐刷新
        private bool TriggerMtfSpawn()
        {
            try
            {
                // 使用LabAPI的原生刷新机制
                var mtfWave = RespawnWaves.PrimaryMtfWave;
                if (mtfWave != null)
                {
                    mtfWave.InstantRespawn(); // 立即刷新九尾狐
                    return true;
                }
                else
                {
                    return false;
                }
            }
            catch (System.Exception ex)
            {
                return false;
            }
        }

        // 触发混沌分裂者刷新
        private bool TriggerChaosSpawn()
        {
            try
            {
                // 使用LabAPI的原生刷新机制
                var chaosWave = RespawnWaves.PrimaryChaosWave;
                if (chaosWave != null)
                {
                    chaosWave.InstantRespawn(); // 立即刷新混沌分裂者
                    return true;
                }
                else
                {
                    return false;
                }
            }
            catch (System.Exception ex)
            {
                return false;
            }
        }

        // -------------------- 定期提示系统 --------------------
        
        private void StartPeriodicTipsSystem()
        {
            try
            {
                Timing.CallDelayed(1f, () =>
                {
                    CheckPeriodicTips();
                    
                    // 每1秒检查一次提示状态
                    Timing.CallDelayed(1f, () => StartPeriodicTipsSystem());
                });
            }
            catch (System.Exception ex)
            {
                // 出错后重新启动检测
                Timing.CallDelayed(5f, () => StartPeriodicTipsSystem());
            }
        }
        
        private void StartPeriodicTipsForRound()
        {
            try
            {
                roundStartTimeForTips = UnityEngine.Time.time;
                isPeriodicTipsActive = true;
            }
            catch (System.Exception ex)
            {
            }
        }
        
        private void CheckPeriodicTips()
        {
            try
            {
                if (!isPeriodicTipsActive) return;
                
                float currentTime = UnityEngine.Time.time;
                float elapsedTime = currentTime - roundStartTimeForTips;
                
                // 12分钟后停止发送提示
                if (elapsedTime >= 720f) // 12分钟 = 720秒
                {
                    isPeriodicTipsActive = false;
                    return;
                }
                
                // 检查是否到了发送提示的时间
                // 第一次：60秒后，之后每120秒一次
                if (elapsedTime >= 60f && (elapsedTime - 60f) % 120f < 1f)
                {
                    SendRandomTip();
                }
            }
            catch (System.Exception ex)
            {
            }
        }
        
        private void SendRandomTip()
        {
            try
            {
                string[] tips = {
                    "<size=25>[ ! ]欢迎加入我们的Q群，群号为795339397！</size>",
                    "<size=25>[ ! ]如果遇到问题，可寻找服务器管理员并反应问题</size>",
                    "<size=25>[ ! ]开小卖铺一定要学会食人树，被打了找管理也没用(●'◡'●)</size>",
                    "<size=25>[ ! ]SCP-CN-X是一个强悍的角色，当服务器只有2人时一定要注意他！</size>",
                    "<size=25>[ ! ]SCP-072-2是九尾狐最有力的帮手</size>",
                    "<size=25>[ ! ]如果你是新手，请先熟悉地图和角色，不要盲目行动！</size>",
                    "<size=25>[ ! ]管理滥用权限怎么办？超管和腐竹是你最坚强的后盾！</size>",
                    "<size=25>[ ! ]我们正在招收服务器宣传人员哦，有兴趣的可加Q群找腐竹申请，有成果后你可以得到一笔对等的报酬或VIP！</size>",
                    "<size=25>[ ! ]我们正在招收服务器宣传人员哦，有兴趣的可加Q群找腐竹申请，有成果后你可以得到一笔对等的报酬或VIP！</size>",
                    "<size=25>[ ! ]我们正在招收服务器宣传人员哦，有兴趣的可加Q群找腐竹申请，有成果后你可以得到一笔对等的报酬或VIP！</size>",
                };
                
                // 随机选择一条提示
                var random = new System.Random();
                string selectedTip = tips[random.Next(tips.Length)];
                
                // 向所有玩家发送提示
                foreach (var player in Player.List)
                {
                    if (player != null)
                    {
                        player.SendBroadcast(selectedTip, 8);
                    }
                }
            }
            catch (System.Exception ex)
            {
            }
        }


        // 发送欢迎公告和新手指引公告
        private void SendWelcomeAndNewbieAnnouncements()
        {
            try
            {
                // 检查是否是"谁是内鬼"模式
                bool isSSNGMode = IsSSNGModeEnabled();
                
                // 向所有玩家发送服务器欢迎公告
                foreach (var player in Player.List)
                {
                    if (player != null)
                    {
                        if (isSSNGMode)
                        {
                            // "谁是内鬼"模式的欢迎公告
                            player.SendBroadcast("欢迎来到<color=#00FFFF>咕咕嘎嘎服务器</color>谁是内鬼模式\n" +
                                               "<size=25><color=purple>本局身份卡已发放，请详见屏幕底部任务卡和身份卡</color></size>\n" +
                                               "<size=25><color=green>.voteng tp发起投票 .votepm [玩家编号]投票给指定玩家</color></size>", 20);
                            }
                            else
                            {
                            // 正常模式的欢迎公告
                            player.SendBroadcast("<size=40>欢迎进入<color=#00FFFF>咕咕嘎嘎服务器</color>！</size>\n<size=25><color=red>服务器插件目前有些许BUG，敬请谅解和及时报告，无限体力正在修复中</color></size>\n<size=25>服务器QQ群：<color=green>765339397</size>", 20);
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
            }
        }

        // 启动随机锁门系统
        private void StartRandomDoorLockSystem()
        {
            try
            {
                // 延迟30秒后开始第一次锁门
                Timing.CallDelayed(30f, () =>
                {
                    try
                    {
                        RandomLockDoors();
                    }
                    catch (System.Exception ex)
                    {
                    }
                });
            }
            catch (System.Exception ex)
            {
            }
        }

        // 随机锁定门
        private void RandomLockDoors()
        {
            try
            {
                // 先解锁之前锁定的门
                UnlockPreviousDoors();
                
                // 获取所有可用的门
                var allDoors = GetAllAvailableDoors();
                if (allDoors.Count < 3)
                {
                    ScheduleNextDoorLock();
                    return;
                }
                
                // 随机选择3扇门
                var random = new System.Random();
                var selectedDoors = new List<Door>();
                var availableDoors = new List<Door>(allDoors);
                
                for (int i = 0; i < 3 && availableDoors.Count > 0; i++)
                {
                    var index = random.Next(availableDoors.Count);
                    var door = availableDoors[index];
                    selectedDoors.Add(door);
                    availableDoors.RemoveAt(index);
                }
                
                // 锁定选中的门
                var currentTime = UnityEngine.Time.time;
                foreach (var door in selectedDoors)
                {
                    try
                    {
                        door.IsLocked = true;
                        currentlyLockedDoors.Add(door);
                        doorUnlockTimes[door] = currentTime + 30f; // 30秒后解锁
                    }
                    catch { }
                }
                
                // 安排下一次锁门
                ScheduleNextDoorLock();
            }
            catch (System.Exception ex)
            {
                ScheduleNextDoorLock();
            }
        }

        // 解锁之前的门
        private void UnlockPreviousDoors()
        {
            try
            {
                foreach (var door in currentlyLockedDoors)
                {
                    try
                    {
                        door.IsLocked = false;
                    }
                    catch { }
                }
                
                currentlyLockedDoors.Clear();
                doorUnlockTimes.Clear();
                
                if (currentlyLockedDoors.Count > 0)
                {
                }
            }
            catch (System.Exception ex)
            {
            }
        }

        // 获取所有可用的门
        private List<Door> GetAllAvailableDoors()
        {
            var availableDoors = new List<Door>();
            
            try
            {
                // 获取所有门的方法可能因API版本而异
                var doorsProp = typeof(Door).GetProperty("List");
                if (doorsProp != null)
                {
                    var doors = doorsProp.GetValue(null) as System.Collections.IEnumerable;
                    if (doors != null)
                    {
                        foreach (var obj in doors)
                        {
                            var door = obj as Door;
                            if (door != null && !door.IsLocked)
                            {
                                availableDoors.Add(door);
                            }
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
            }
            
            return availableDoors;
        }

        // 安排下一次锁门
        private void ScheduleNextDoorLock()
        {
            try
            {
                // 30秒后执行下一轮锁门
                Timing.CallDelayed(30f, () =>
                {
                    try
                    {
                        RandomLockDoors();
                    }
                    catch (System.Exception ex)
                    {
                    }
                });
            }
            catch { }
        }

        // 教程角色独立阵营检查系统
        private void StartTutorialFactionCheck()
        {
            // 停止旧的协程（如果存在）
            Timing.KillCoroutines("TutorialFactionCheckCoroutine");
            // 启动新的协程
            Timing.RunCoroutine(TutorialFactionCheckCoroutine(), "TutorialFactionCheckCoroutine");
        }

        private IEnumerator<float> TutorialFactionCheckCoroutine()
        {
            while (true)
            {
                try
                {
                    CheckTutorialFactionStatus();
            }
            catch (System.Exception ex)
            {
                    // 静默处理异常
                }

                yield return Timing.WaitForSeconds(1f); // 每1秒检查一次
            }
        }
        
        private void CheckTutorialFactionStatus()
        {
            try
            {
                // 检查场上玩家情况
                var alivePlayers = Player.List.Where(p => p != null && p.IsAlive).ToList();
                
                // 只在第一次检测时显示详细日志
                if (!hasShownFirstDetectionLog)
                {
                    hasShownFirstDetectionLog = true;
                }
                
                // 判断是否需要锁定游戏（只将SCP-CNX和友利奈绪视为SCP阵营）
                bool shouldLockRound = false;
                
                var tutorialPlayers = alivePlayers.Where(p => p.Role == RoleTypeId.Tutorial).ToList();
                var scpPlayers = alivePlayers.Where(p => IsScpRole(p.Role)).ToList();
                var nonScpPlayers = alivePlayers.Where(p => p.Role != RoleTypeId.Tutorial && !IsScpRole(p.Role)).ToList();
                
                // 只将SCP-CNX和友利奈绪视为SCP阵营，其他教程角色保持中立
                var scpCnxPlayers = tutorialPlayers.Where(p => IsCnx(p)).ToList();
                var yuriNaoPlayers = tutorialPlayers.Where(p => IsYuriNao(p)).ToList();
                var scpTutorialPlayers = scpCnxPlayers.Concat(yuriNaoPlayers).ToList();
                var neutralTutorialPlayers = tutorialPlayers.Where(p => !IsCnx(p) && !IsYuriNao(p)).ToList();
                
                // 将SCP-CNX和友利奈绪视为SCP阵营
                var allScpPlayers = scpTutorialPlayers.Concat(scpPlayers).ToList();
                
                // 锁定条件：
                // 1. 有SCP-CNX或友利奈绪和其他角色 - 锁定
                // 2. 场上有SCP-CNX或友利奈绪和多个其他角色 - 锁定  
                // 3. 场上有SCP-CNX或友利奈绪和多个其他角色 - 锁定
                if (scpTutorialPlayers.Count > 0 && nonScpPlayers.Count > 0)
                {
                    shouldLockRound = true;
                }
                
                // 不锁定条件：
                // 4. 场上只有教程角色 - 不锁定
                // 5. 场上只有教程角色和SCP - 不锁定
                // （这些情况shouldLockRound保持false）
                
                // 更新我们的状态跟踪变量
                tutorialFactionLockActive = shouldLockRound;
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }
        private void OnRoundEndingConditionsCheck(RoundEndingConditionsCheckEventArgs ev)
        {
            try
            {
                // 检查场上玩家情况
                var alivePlayers = Player.List.Where(p => p != null && p.IsAlive).ToList();
                
                bool shouldPreventEnd = false;
                
                var tutorialPlayers = alivePlayers.Where(p => p.Role == RoleTypeId.Tutorial).ToList();
                var scpPlayers = alivePlayers.Where(p => IsScpRole(p.Role)).ToList();
                var nonScpPlayers = alivePlayers.Where(p => p.Role != RoleTypeId.Tutorial && !IsScpRole(p.Role)).ToList();
                
                // 只将SCP-CNX和友利奈绪视为SCP阵营，其他教程角色保持中立
                var scpCnxPlayers = tutorialPlayers.Where(p => IsCnx(p)).ToList();
                var yuriNaoPlayers = tutorialPlayers.Where(p => IsYuriNao(p)).ToList();
                var scpTutorialPlayers = scpCnxPlayers.Concat(yuriNaoPlayers).ToList();
                var neutralTutorialPlayers = tutorialPlayers.Where(p => !IsCnx(p) && !IsYuriNao(p)).ToList();
                
                // SCP-999特殊胜利条件检查
                var scp999Players = alivePlayers.Where(p => IsScp999(p)).ToList();
                if (scp999Players.Count > 0)
                {
                    // 检查是否只剩下SCP-999和其他阵营的玩家
                    var otherPlayers = alivePlayers.Where(p => !IsScp999(p)).ToList();
                    
                    if (otherPlayers.Count > 0)
                    {
                        // 按阵营分组检查
                        var chaosPlayers = otherPlayers.Where(p => p.Role == RoleTypeId.ChaosRifleman || p.Role == RoleTypeId.ChaosMarauder).ToList();
                        var mtfPlayers = otherPlayers.Where(p => p.Role == RoleTypeId.NtfSergeant || p.Role == RoleTypeId.NtfCaptain || p.Role == RoleTypeId.NtfSpecialist).ToList();
                        var dClassPlayers = otherPlayers.Where(p => p.Role == RoleTypeId.ClassD).ToList();
                        var scientistPlayers = otherPlayers.Where(p => p.Role == RoleTypeId.Scientist).ToList();
                        var facilityGuardPlayers = otherPlayers.Where(p => p.Role == RoleTypeId.FacilityGuard).ToList();
                        
                        // 计算各个阵营的有且只有一个阵营有玩家的情况
                        int activeTeamsCount = 0;
                        if (chaosPlayers.Count > 0) activeTeamsCount++;
                        if (mtfPlayers.Count > 0) activeTeamsCount++;
                        if (dClassPlayers.Count > 0) activeTeamsCount++;
                        if (scientistPlayers.Count > 0) activeTeamsCount++;
                        if (facilityGuardPlayers.Count > 0) activeTeamsCount++;
                        
                        // 条件：SCP-999 + (同一阵营的多人 或 单人)
                        // activeTeamsCount == 1 表示只有一个阵营存活
                        // otherPlayers.Count >= 1 表示有其他玩家存在
                        if (activeTeamsCount == 1 && otherPlayers.Count >= 1)
                        {
                            // SCP-999不再被处死，无论如何都保持存活
                            // 发送广播消息

                        }
                    }
                }
                
                // 只将SCP-CNX和友利奈绪视为SCP阵营，阻止游戏结束的条件：
                // 1. 有SCP-CNX或友利奈绪和其他角色 - 阻止
                // 2. 场上有SCP-CNX或友利奈绪和多个其他角色 - 阻止  
                // 3. 场上有SCP-CNX或友利奈绪和多个其他角色 - 阻止
                if (scpTutorialPlayers.Count > 0 && nonScpPlayers.Count > 0)
                {
                    shouldPreventEnd = true;
                }
                
                // 不阻止条件：
                // 4. 场上只有教程角色 - 不阻止
                // 5. 场上只有教程角色和SCP - 不阻止
                // （这些情况shouldPreventEnd保持false）
                
                // 更新状态跟踪变量
                lastRoundEndingPrevented = shouldPreventEnd;
                
                if (shouldPreventEnd)
                {
                    // 阻止游戏结束
                    ev.CanEnd = false;
                }
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }

        // 回合结束时清理所有角色记录
        private void OnRoundEnded(RoundEndedEventArgs ev)
        {
            try
            {
                // 等级系统：逃生经验
                foreach (var player in Player.List)
                {
                    if (player != null && player.IsAlive)
                    {
                        string playerUserId = player.UserId;
                        if (!string.IsNullOrEmpty(playerUserId))
                        {
                            // 检查是否为D级人员或科学家
                            if (player.Role == RoleTypeId.ClassD || player.Role == RoleTypeId.Scientist)
                            {
                                // D级人员/科学家逃生：EXP+200
                                AddExperience(player, 200, "成功逃生");
                                var playerData = GetPlayerLevelData(playerUserId);
                                playerData.TotalEscapes++;
                            }
                        }
                    }
                }
                
                // 保存等级数据
                SavePlayerLevelData();
                
            // 清理所有角色记录，准备下一回合
            zhuYiPlayerIds.Clear();
            cnxPlayerIds.Clear();
            scp181PlayerIds.Clear();
            scp076PlayerIds.Clear();
            scp076SpawnedThisRound.Clear(); // 清理防重复记录
            
                // 清理超大物品系统记录
                giantScp500PickupCount.Clear();
                giantScp1853PickupCount.Clear();
                viagraUsers.Clear();
                
                // 清理伟哥提示系统
                viagraHintPlayers.Clear();
                viagraHintCoroutineRunning = false;
                
                // 停止SCP治疗系统
                scpHealCoroutineRunning = false;
                sealTeamHealCoroutineRunning = false;
                
                // 清理聊天系统
                bcUsageCount.Clear();
                
                // 清理海豹突击队系统
                sealTeamMemberIds.Clear();
                sealTeamLeaderIds.Clear();
                recentlyRevivedCiPlayers.Clear();
                isSealTeamSpawnInProgress = false;
                
                // 清理SCP-999系统
                scp999PlayerIds.Clear();
                
                
                // 重置位置记录
                giantScp500Position1 = Vector3.zero;
                giantScp500Position2 = Vector3.zero;
                giantScp1853Position = Vector3.zero;
                
                // 清理造反系统
                // 清理特殊医疗包系统
                specialMedicalPackSerials.Clear();
                specialMedicalPackPositions.Clear();
                
            // 清理SCP-914状态提示数据
            playersInScp914Area.Clear();
            
            
            // 清理定期提示系统数据
            isPeriodicTipsActive = false;
            roundStartTimeForTips = 0f;
            
            
            // 清理教程角色独立阵营系统数据
            tutorialFactionLockActive = false;
            lastTutorialFactionStatus = false;
            lastRoundEndingPrevented = false;
            hasShownFirstDetectionLog = false;

                // 清理等级显示系统
                CleanupPlayerDisplaySystem();
                
                // 清理队友数量显示系统
                CleanupTeammateCountSystem();
                
                // 清理随机锁门系统
                UnlockPreviousDoors();
                
                // 注意：experiencedPlayerUserIds 不清理，用于持久化记录已体验过的玩家
            }
            catch (System.Exception ex)
            {
            }
        }

        // -------------------- SCP-181幸运机制 --------------------
        
        private void HandleScp181LuckyPickup(Player player, object pickup)
        {
            try
            {
                // 检查玩家是否还是SCP-181身份（防止混沌后仍然触发）
                if (!IsScp181(player)) return;
                
                // 尝试多种方式获取物品类型
                ItemType? itemType = null;
                
                // 方法1: 尝试ItemType属性
                var typeProp = pickup?.GetType().GetProperty("ItemType");
                if (typeProp != null)
                {
                    itemType = typeProp.GetValue(pickup) as ItemType?;
                }
                
                // 方法2: 尝试Type属性
                if (itemType == null)
                {
                    var typeProp2 = pickup?.GetType().GetProperty("Type");
                    if (typeProp2 != null)
                    {
                        itemType = typeProp2.GetValue(pickup) as ItemType?;
                    }
                }
                
                // 方法3: 尝试直接访问Item属性
                if (itemType == null)
                {
                    var itemProp = pickup?.GetType().GetProperty("Item");
                    if (itemProp != null)
                    {
                        var item = itemProp.GetValue(pickup);
                        if (item != null)
                        {
                            var itemTypeProp = item.GetType().GetProperty("Type");
                            if (itemTypeProp != null)
                            {
                                itemType = itemTypeProp.GetValue(item) as ItemType?;
                            }
                        }
                    }
                }
                
                if (itemType == null) return;
                
                // SCP-181幸运事件：一次只能触发一项
                var randomValue = UnityEngine.Random.Range(0f, 100f);
                
                // 1. 2%概率双倍获得该物品
                if (randomValue < 2f)
                    {
                        player.AddItem(itemType.Value);
                        player.SendHint("[181幸运]刚刚好像是两个", 3f);
                        return; // 触发后直接返回，不触发其他幸运事件
                    }
                
                // 2. 钥匙卡升级机制（如果拾取的是钥匙卡）
                if (IsKeycard(itemType.Value))
                {
                    HandleKeycardUpgrade(player, itemType.Value);
                    return; // 触发后直接返回，不触发其他幸运事件
                }
                
                // 3. 8%概率获得枪械
                if (randomValue < 2f) // 2% + 8% = 10%
                {
                    GiveRandomWeaponToScp181(player);
                    return; // 触发后直接返回
                }
            }
            catch (System.Exception ex)
            {
            }
        }
        
        private void HandleScp181LuckyPickupAfterPickup(Player player, object item)
        {
            try
            {
                // 检查玩家是否还是SCP-181身份（防止混沌后仍然触发）
                if (!IsScp181(player)) return;
                
                // 尝试多种方式获取物品类型
                ItemType? itemType = null;
                
                // 方法1: 尝试ItemType属性
                var typeProp = item?.GetType().GetProperty("ItemType");
                if (typeProp != null)
                {
                    itemType = typeProp.GetValue(item) as ItemType?;
                }
                
                // 方法2: 尝试Type属性
                if (itemType == null)
                {
                    var typeProp2 = item?.GetType().GetProperty("Type");
                    if (typeProp2 != null)
                    {
                        itemType = typeProp2.GetValue(item) as ItemType?;
                    }
                }
                
                if (itemType == null) return;
                
                // SCP-181幸运事件：一次只能触发一项（拾取后处理）
                var randomValue = UnityEngine.Random.Range(0f, 100f);
                
                // 1. 2%概率双倍获得该物品
                if (randomValue < 2f)
                    {
                        player.AddItem(itemType.Value);
                        player.SendHint("[181幸运]刚刚好像是两个", 3f);
                        return; // 触发后直接返回，不触发其他幸运事件
                    }
                
                // 2. 钥匙卡升级机制（如果拾取的是钥匙卡）
                if (IsKeycard(itemType.Value))
                {
                    HandleKeycardUpgrade(player, itemType.Value);
                    return; // 触发后直接返回，不触发其他幸运事件
                }
                
                // 3. 8%概率获得枪械
                if (randomValue < 10f) // 2% + 8% = 10%
                {
                    GiveRandomWeaponToScp181(player);
                    return; // 触发后直接返回
                }
            }
            catch (System.Exception ex)
            {
            }
        }
        
        private void HandleKeycardUpgrade(Player player, ItemType currentKeycard)
        {
            try
            {
                ItemType? upgradedKeycard = null;
                
                switch (currentKeycard)
                {
                    case ItemType.KeycardJanitor:
                        // 清洁工：5%科学家 + 5%区域总监 + 5%研究主管 + 5%设施总监
                        var janitorRoll = UnityEngine.Random.Range(0f, 100f);
                        if (janitorRoll < 5f) upgradedKeycard = ItemType.KeycardScientist;
                        else if (janitorRoll < 10f) upgradedKeycard = ItemType.KeycardZoneManager;
                        else if (janitorRoll < 15f) upgradedKeycard = ItemType.KeycardResearchCoordinator;
                        else if (janitorRoll < 20f) upgradedKeycard = ItemType.KeycardFacilityManager;
                        break;
                        
                    case ItemType.KeycardScientist:
                        // 科学家：5%区域总监 + 5%研究主管 + 5%设施总监
                        var scientistRoll = UnityEngine.Random.Range(0f, 100f);
                        if (scientistRoll < 5f) upgradedKeycard = ItemType.KeycardZoneManager;
                        else if (scientistRoll < 10f) upgradedKeycard = ItemType.KeycardResearchCoordinator;
                        else if (scientistRoll < 15f) upgradedKeycard = ItemType.KeycardFacilityManager;
                        break;
                        
                    case ItemType.KeycardZoneManager:
                        // 区域总监：5%研究主管 + 5%设施总监
                        var zoneRoll = UnityEngine.Random.Range(0f, 100f);
                        if (zoneRoll < 5f) upgradedKeycard = ItemType.KeycardResearchCoordinator;
                        else if (zoneRoll < 10f) upgradedKeycard = ItemType.KeycardFacilityManager;
                        break;
                        
                    case ItemType.KeycardResearchCoordinator:
                        // 研究主管：5%设施总监
                        if (UnityEngine.Random.Range(0f, 100f) < 5f)
                        {
                            upgradedKeycard = ItemType.KeycardFacilityManager;
                        }
                        break;
                }
                
                if (upgradedKeycard.HasValue)
                {
                    // 移除原钥匙卡
                    RemoveKeycardFromInventory(player, currentKeycard);
                    
                    // 添加升级后的钥匙卡
                    player.AddItem(upgradedKeycard.Value);
                    
                    player.SendHint("[181幸运]这张卡其实只是套了个低等级的壳", 3f);
                }
            }
            catch (System.Exception ex)
            {
            }
        }
        
        private void RemoveKeycardFromInventory(Player player, ItemType keycardType)
        {
            try
            {
            if (player == null) return;
            
            // 方法1：使用LabAPI的RemoveItem方法
                player.RemoveItem(keycardType, 1);
                
                // 方法2：使用反射直接操作背包，确保删除
                try
                {
                    var inventoryProp = player.GetType().GetProperty("Inventory");
                    if (inventoryProp != null)
                    {
                        var inventory = inventoryProp.GetValue(player);
                        if (inventory != null)
                        {
                            var itemsProp = inventory.GetType().GetProperty("Items");
                            if (itemsProp != null)
                            {
                                var items = itemsProp.GetValue(inventory) as System.Collections.IEnumerable;
                                if (items != null)
                                {
                                    var itemsList = new System.Collections.Generic.List<object>();
                                    foreach (var item in items)
                                    {
                                        itemsList.Add(item);
                                    }
                                    
                                    // 查找并移除指定类型的钥匙卡
                                    for (int i = itemsList.Count - 1; i >= 0; i--)
                                    {
                                        var item = itemsList[i];
                                        var itemTypeProp = item.GetType().GetProperty("Type");
                                        if (itemTypeProp != null)
                                        {
                                            var itemType = itemTypeProp.GetValue(item);
                                            if (itemType != null && itemType.Equals(keycardType))
                                            {
                                                // 移除这个物品
                                                var removeMethod = inventory.GetType().GetMethod("RemoveItem");
                                                if (removeMethod != null)
                                                {
                                                    removeMethod.Invoke(inventory, new object[] { item });
                                                    break;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch (System.Exception ex)
                {
                }
            }
            catch (System.Exception ex)
            {
            }
        }
        
        private void GiveRandomWeaponToScp181(Player player)
        {
            try
            {
                var weapons = new ItemType[]
                {
                    ItemType.GunCOM15,
                    ItemType.GunCOM18,
                    ItemType.GunE11SR,
                    ItemType.GunCrossvec,
                    ItemType.GunFSP9,
                    ItemType.GunLogicer,
                    ItemType.GunAK,
                    ItemType.GunShotgun
                };
                
                var randomWeapon = weapons[UnityEngine.Random.Range(0, weapons.Length)];
                player.AddItem(randomWeapon);
                
                // 给予相应弹药
                switch (randomWeapon)
                {
                    case ItemType.GunCOM15:
                    case ItemType.GunCOM18:
                        player.AddAmmo(ItemType.Ammo9x19, 30);
                        break;
                    case ItemType.GunE11SR:
                    case ItemType.GunCrossvec:
                    case ItemType.GunFSP9:
                        player.AddAmmo(ItemType.Ammo556x45, 60);
                        break;
                    case ItemType.GunLogicer:
                    case ItemType.GunAK:
                        player.AddAmmo(ItemType.Ammo762x39, 60);
                        break;
                    case ItemType.GunShotgun:
                        player.AddAmmo(ItemType.Ammo12gauge, 20);
                        break;
                }
                
                player.SendHint("[181幸运]昨天你造反的时候好像藏了枪", 3f);
            }
            catch (System.Exception ex)
            {
            }
        }
        
        private bool HandleScp181LuckyDodge(Player player)
        {
            try
            {
                // 30%概率免除伤害
                if (UnityEngine.Random.Range(0f, 100f) < 30f)
                {
                    player.SendHint("[181幸运]你侧身闪避了刚刚的攻击", 3f);
                    return true;
                }
                return false;
            }
            catch (System.Exception ex)
            {
                return false;
            }
        }
        
        private bool IsKeycard(ItemType itemType)
        {
            return itemType == ItemType.KeycardJanitor ||
                   itemType == ItemType.KeycardScientist ||
                   itemType == ItemType.KeycardZoneManager ||
                   itemType == ItemType.KeycardResearchCoordinator ||
                   itemType == ItemType.KeycardGuard ||
                   itemType == ItemType.KeycardFacilityManager ||
                   itemType == ItemType.KeycardContainmentEngineer ||
                   itemType == ItemType.KeycardMTFCaptain ||
                   itemType == ItemType.KeycardO5;
        }
        

        
        // 加载玩家等级数据
        private void LoadPlayerLevelData()
        {
            try
            {
                LabApi.Features.Console.Logger.Info($"[等级系统] 尝试从以下路径加载数据: {levelDataFilePath}");
                
                if (File.Exists(levelDataFilePath))
                {
                    string[] lines = File.ReadAllLines(levelDataFilePath);
                    LabApi.Features.Console.Logger.Info($"[等级系统] 找到数据文件，包含 {lines.Length} 行数据");
                    
                    foreach (string line in lines)
                    {
                        if (string.IsNullOrEmpty(line)) continue;
                        
                        string[] parts = line.Split('|');
                        if (parts.Length >= 8)
                        {
                            var data = new PlayerLevelData
                            {
                                UserId = parts[0],
                                PlayerName = parts[1],
                                Level = int.Parse(parts[2]),
                                Experience = int.Parse(parts[3]),
                                TotalKills = int.Parse(parts[4]),
                                TotalEscapes = int.Parse(parts[5]),
                                ScpKills = int.Parse(parts[6]),
                                HumanKills = int.Parse(parts[7])
                            };
                            playerLevelData[data.UserId] = data;
                        }
                    }
                    
                    LabApi.Features.Console.Logger.Info($"[等级系统] 成功加载 {playerLevelData.Count} 个玩家的等级数据");
                }
                else
                {
                    LabApi.Features.Console.Logger.Info($"[等级系统] 数据文件不存在，将创建新文件");
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[等级系统] 加载数据失败: {ex.Message}");
            }
        }
        
        // 保存玩家等级数据
        private void SavePlayerLevelData()
        {
            try
            {
                var lines = new List<string>();
                foreach (var data in playerLevelData.Values)
                {
                    string line = $"{data.UserId}|{data.PlayerName}|{data.Level}|{data.Experience}|{data.TotalKills}|{data.TotalEscapes}|{data.ScpKills}|{data.HumanKills}";
                    lines.Add(line);
                }
                
                // 确保目录存在
                string directory = Path.GetDirectoryName(levelDataFilePath);
                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                
                File.WriteAllLines(levelDataFilePath, lines);
                
                // 调试信息：记录保存成功
                LabApi.Features.Console.Logger.Info($"[等级系统] 数据已保存到: {levelDataFilePath}, 玩家数量: {playerLevelData.Count}");
            }
            catch (System.Exception ex)
            {
                // 记录错误信息
                LabApi.Features.Console.Logger.Error($"[等级系统] 保存数据失败: {ex.Message}");
            }
        }
        
        // 获取玩家等级数据
        private PlayerLevelData GetPlayerLevelData(string userId)
        {
            if (!playerLevelData.ContainsKey(userId))
            {
                playerLevelData[userId] = new PlayerLevelData
                {
                    UserId = userId,
                    PlayerName = "",
                    Level = 1,
                    Experience = 0,
                    TotalKills = 0,
                    TotalEscapes = 0,
                    ScpKills = 0,
                    HumanKills = 0
                };
            }
            return playerLevelData[userId];
        }

        // -------------------- VIP系统核心方法 --------------------

        // 加载VIP玩家数据
        private void LoadVipData()
        {
            try
            {
                LabApi.Features.Console.Logger.Info($"[VIP系统] 尝试从以下路径加载VIP数据: {vipDataFilePath}");

                if (File.Exists(vipDataFilePath))
                {
                    string[] lines = File.ReadAllLines(vipDataFilePath);
                    LabApi.Features.Console.Logger.Info($"[VIP系统] 找到VIP数据文件，包含 {lines.Length} 行数据");

                    foreach (string line in lines)
                    {
                        if (string.IsNullOrEmpty(line)) continue;

                        string[] parts = line.Split('|');
                        if (parts.Length >= 1)
                        {
                            string userId = parts[0].Trim();
                            if (!string.IsNullOrEmpty(userId))
                            {
                                vipPlayers[userId] = true;
                            }
                        }
                    }

                    LabApi.Features.Console.Logger.Info($"[VIP系统] 成功加载 {vipPlayers.Count} 个VIP玩家");
                }
                else
                {
                    LabApi.Features.Console.Logger.Info($"[VIP系统] VIP数据文件不存在，将创建新文件");
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[VIP系统] 加载VIP数据失败: {ex.Message}");
            }
        }

        // 保存VIP玩家数据
        private void SaveVipData()
        {
            try
            {
                var lines = new List<string>();
                foreach (var kvp in vipPlayers)
                {
                    if (kvp.Value) // 只保存VIP玩家
                    {
                        lines.Add(kvp.Key);
                    }
                }

                // 确保目录存在
                string directory = Path.GetDirectoryName(vipDataFilePath);
                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllLines(vipDataFilePath, lines);

                LabApi.Features.Console.Logger.Info($"[VIP系统] VIP数据已保存到: {vipDataFilePath}, VIP玩家数量: {vipPlayers.Count}");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[VIP系统] 保存VIP数据失败: {ex.Message}");
            }
        }

        // 检查玩家是否为VIP
        private bool IsVip(Player player)
        {
            if (player == null) return false;
            string userId = player.UserId;
            if (string.IsNullOrEmpty(userId)) return false;
            
            return vipPlayers.ContainsKey(userId) && vipPlayers[userId];
        }

        // 检查玩家是否为VIP（通过UserId）
        private bool IsVip(string userId)
        {
            if (string.IsNullOrEmpty(userId)) return false;
            return vipPlayers.ContainsKey(userId) && vipPlayers[userId];
        }
        
        // 添加经验
        private void AddExperience(Player player, int exp, string reason = "")
        {
            if (player == null) return;
            
            string userId = player.UserId;
            if (string.IsNullOrEmpty(userId)) return; // 如果没有UserId则跳过

            // VIP玩家获得1.5倍经验
            int finalExp = exp;
            if (IsVip(player))
            {
                finalExp = (int)(exp * 1.5f);
            }
            
            var levelData = GetPlayerLevelData(userId);
            levelData.PlayerName = player.Nickname;
            levelData.Experience += finalExp;
            
            // 显示经验获取提示
            string message = $"+{finalExp} 经验";
            if (!string.IsNullOrEmpty(reason))
            {
                message += $" ({reason})";
            }
            
            // VIP玩家显示额外信息
            if (IsVip(player) && finalExp > exp)
            {
                message += $" <color=yellow>[VIP 1.5倍]</color>";
            }
            
            message += $"\n当前经验: {levelData.Experience}";
            
            player.SendHint(message, 3f);
            
            // 检查升级
            CheckLevelUp(player, levelData);
            
            // 立即保存数据
            SavePlayerLevelData();
        }
        
        // 检查升级
        private void CheckLevelUp(Player player, PlayerLevelData levelData)
        {
            int newLevel = CalculateLevel(levelData.Experience);
            if (newLevel > levelData.Level)
            {
                int oldLevel = levelData.Level;
                levelData.Level = newLevel;
                
                // 显示升级提示
                player.SendHint($"\n \n \n \n \n 🎉 升级了！\n等级: {oldLevel} → {newLevel}", 5f);
            }
        }
        
        // 计算等级
        private int CalculateLevel(int experience)
        {
            int level = 1;
            int expNeeded = 0;
            
            // Lv1-10: 每级15EXP
            for (int i = 1; i <= 10; i++)
            {
                expNeeded += 15;
                if (experience >= expNeeded)
                    level = i + 1;
                else
                    break;
            }
            
            // Lv11-20: 每级50EXP
            for (int i = 11; i <= 20; i++)
            {
                expNeeded += 50;
                if (experience >= expNeeded)
                    level = i + 1;
                else
                    break;
            }
            
            // Lv21-30: 每级100EXP
            for (int i = 21; i <= 30; i++)
            {
                expNeeded += 100;
                if (experience >= expNeeded)
                    level = i + 1;
                else
                    break;
            }
            
            // Lv31-40: 每级150EXP
            for (int i = 31; i <= 40; i++)
            {
                expNeeded += 150;
                if (experience >= expNeeded)
                    level = i + 1;
                else
                    break;
            }
            
            // Lv41-60: 每级300EXP
            for (int i = 41; i <= 60; i++)
            {
                expNeeded += 300;
                if (experience >= expNeeded)
                    level = i + 1;
                else
                    break;
            }
            
            // Lv61-70: 每级500EXP
            for (int i = 61; i <= 70; i++)
            {
                expNeeded += 500;
                if (experience >= expNeeded)
                    level = i + 1;
                else
                    break;
            }
            
            // Lv71-80: 每级2000EXP
            for (int i = 71; i <= 80; i++)
            {
                expNeeded += 2000;
                if (experience >= expNeeded)
                    level = i + 1;
                else
                    break;
            }
            
            return level;
        }
        
        // 获取角色名称
        private string GetRoleDisplayName(Player player)
        {
            if (player == null) return "未知";
            
            // 检查插件角色
            if (cnxPlayerIds.Contains(player.PlayerId))
                return "SCP-CN-X";
            if (scp181PlayerIds.Contains(player.PlayerId))
                return "SCP-181";
            if (scp999PlayerIds.Contains(player.PlayerId))
                return "SCP-999";
            if (scp0762PlayerIds.Contains(player.PlayerId))
                return "SCP-076-2";
            if (sealTeamMemberIds.Contains(player.PlayerId))
                return "海豹突击队";
            if (sealTeamLeaderIds.Contains(player.PlayerId))
                return "海豹突击队队长";
            if (dragonMasterPlayerIds.Contains(player.PlayerId))
                return "驯龙高手";
            if (toothlessPlayerIds.Contains(player.PlayerId))
                return "无牙仔";
            if (IsScp520(player))
                return "SCP-520";
            if (IsThief(player))
                return "小偷";
            if (IsYuriNao(player))
                return "友利奈绪";
            
            // 检查原生角色
            switch (player.Role)
            {
                case RoleTypeId.ClassD:
                    return "D级人员";
                case RoleTypeId.Scientist:
                    return "科学家";
                case RoleTypeId.FacilityGuard:
                    return "设施警卫";
                case RoleTypeId.NtfSergeant:
                    return "九尾狐中士";
                case RoleTypeId.NtfSpecialist:
                    return "九尾狐专家";
                case RoleTypeId.NtfCaptain:
                    return "九尾狐队长";
                case RoleTypeId.ChaosRifleman:
                    return "混沌分裂者步枪手";
                case RoleTypeId.ChaosMarauder:
                    return "混沌分裂者掠夺者";
                case RoleTypeId.ChaosRepressor:
                    return "混沌分裂者镇压者";
                case RoleTypeId.ChaosConscript:
                    return "混沌分裂者新兵";
                case RoleTypeId.Scp049:
                    return "SCP-049";
                case RoleTypeId.Scp079:
                    return "SCP-079";
                case RoleTypeId.Scp096:
                    return "SCP-096";
                case RoleTypeId.Scp106:
                    return "SCP-106";
                case RoleTypeId.Scp173:
                    return "SCP-173";
                case RoleTypeId.Scp939:
                    return "SCP-939";
                case RoleTypeId.Scp3114:
                    return "SCP-3114";
                case RoleTypeId.Tutorial:
                    return "教程角色";
                default:
                    return player.Role.ToString();
            }
        }
        
        // 获取等级名称
        private string GetLevelName(int level)
        {
            if (level >= 1 && level <= 10) return "初出茅庐";
            if (level >= 11 && level <= 20) return "小有成就";
            if (level >= 21 && level <= 30) return "驾轻就熟";
            if (level >= 31 && level <= 40) return "深入火海";
            if (level >= 41 && level <= 60) return "悠然自得";
            if (level >= 61 && level <= 79) return "骨灰元老";
            if (level >= 80) return "肉身成佛";
            return "初出茅庐";
        }
        

        // 为所有在线玩家启动等级显示系统
        private void StartLevelDisplayForAllPlayers()
        {
            try
            {
                var allPlayers = Player.List;
                foreach (var player in allPlayers)
                {
                    if (player != null)
                    {
                        StartPlayerDisplay(player);
                    }
                }
                LabApi.Features.Console.Logger.Info($"[等级显示] 已为 {allPlayers.Count()} 个在线玩家启动等级显示系统");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[等级显示] 启动所有玩家等级显示失败: {ex.Message}");
            }
        }
        
        // 常亮显示系统
        private void StartPlayerDisplay(Player player)
        {
            if (player == null) return;
            
            string userId = player.UserId;
            if (string.IsNullOrEmpty(userId))
            {
                // 如果UserId为空，延迟重试
                Timing.CallDelayed(2f, () => {
                    if (player != null && !string.IsNullOrEmpty(player.UserId))
                    {
                        StartPlayerDisplay(player);
                    }
                });
                return;
            }
            
            // 停止之前的显示协程
            if (playerDisplayCoroutines.ContainsKey(userId))
            {
                Timing.KillCoroutines(playerDisplayCoroutines[userId]);
                playerDisplayCoroutines.Remove(userId);
            }

            // 清空所有相关记录，确保从0开始
            CleanupPlayerRecords(userId);

            // 立即启动显示协程，避免延迟调用冲突
            try
            {
                if (player != null)
                {
                    string coroutineId = $"PlayerDisplay_{userId}";
                    playerDisplayCoroutines[userId] = Timing.RunCoroutine(PlayerDisplayCoroutine(player), coroutineId);
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[等级显示] 启动显示协程失败: {ex.Message}");
            }
        }

        // 发放等级补偿（仅D级人员和科学家）
        private void GiveLevelRewards()
        {
            try
            {
                var allPlayers = Player.List;
                foreach (var player in allPlayers)
                {
                    if (player != null && player.IsAlive)
                    {
                        // 只发放给D级人员和科学家
                        if (player.Role == RoleTypeId.ClassD || player.Role == RoleTypeId.Scientist)
                        {
            string userId = player.UserId;
                            if (!string.IsNullOrEmpty(userId))
                            {
                                var levelData = GetPlayerLevelData(userId);
                                int level = CalculateLevel(levelData.Experience);

                                // 根据等级发放补偿
                                GiveRewardToPlayer(player, level);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[等级补偿] 发放等级补偿失败: {ex.Message}");
            }
        }

        // 给玩家发放等级补偿
        private void GiveRewardToPlayer(Player player, int level)
        {
            try
            {
                List<ItemType> rewards = new List<ItemType>();
                string rewardText = "";

                if (level >= 1 && level <= 10)
                {
                    // LV1-10：清洁工卡
                    rewards.Add(ItemType.KeycardJanitor);
                    rewardText = "清洁工卡";
                }
                else if (level >= 11 && level <= 20)
                {
                    // LV11-20：科学家卡
                    rewards.Add(ItemType.KeycardScientist);
                    rewardText = "科学家卡";
                }
                else if (level >= 21 && level <= 30)
                {
                    // LV21-30：科学家卡+医疗包
                    rewards.Add(ItemType.KeycardScientist);
                    rewards.Add(ItemType.Medkit);
                    rewardText = "科学家卡 + 医疗包";
                }
                else if (level >= 31 && level <= 40)
                {
                    // LV31-40：科学家卡+SCP207
                    rewards.Add(ItemType.KeycardScientist);
                    rewards.Add(ItemType.SCP207);
                    rewardText = "科学家卡 + SCP-207";
                }
                else if (level >= 41 && level <= 60)
                {
                    // LV41-60：设施警卫卡+SCP207
                    rewards.Add(ItemType.KeycardGuard);
                    rewards.Add(ItemType.SCP207);
                    rewardText = "设施警卫卡 + SCP-207";
                }
                else if (level >= 61 && level <= 79)
                {
                    // LV61-79：设施警卫卡+SCP207*2
                    rewards.Add(ItemType.KeycardGuard);
                    rewards.Add(ItemType.SCP207);
                    rewards.Add(ItemType.SCP207);
                    rewardText = "设施警卫卡 + SCP-207×2";
                }
                else if (level >= 80)
                {
                    // LV80:设施主管卡+SCP207*4
                    rewards.Add(ItemType.KeycardFacilityManager);
                    rewards.Add(ItemType.SCP207);
                    rewards.Add(ItemType.SCP207);
                    rewards.Add(ItemType.SCP207);
                    rewards.Add(ItemType.SCP207);
                    rewardText = "设施主管卡 + SCP-207×4";
                }

                // 发放物品
                if (rewards.Count > 0)
                {
                    foreach (var item in rewards)
                    {
                        player.AddItem(item);
                    }

                    // 显示补偿提示
                    ShowLevelRewardNotification(player, rewardText);
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[等级补偿] 给玩家 {player.Nickname} 发放补偿失败: {ex.Message}");
            }
        }

        // 显示等级补偿通知
        private void ShowLevelRewardNotification(Player player, string rewardText)
        {
            try
            {
                // 使用扩展框架显示提示
                string notificationText = $"<color=#FFD700>你已获得等级奖励</color>\n<color=#00FF00>{rewardText}</color>";

                // 创建Hint对象
                Hint hint = new Hint
                {
                    Text = notificationText,
                    FontSize = 24,
                    YCoordinate = 700,
                };

                // 获取PlayerDisplay并添加hint
                PlayerDisplay playerDisplay = PlayerDisplay.Get(player);
                if (playerDisplay != null)
                {
                    playerDisplay.AddHint(hint);

                    // 25秒后移除hint
                    Timing.CallDelayed(25f, () =>
                    {
                        try
                        {
                            if (playerDisplay != null)
                            {
                                playerDisplay.RemoveHint(hint);
                            }
                        }
                        catch (Exception ex)
                        {
                            LabApi.Features.Console.Logger.Error($"[等级补偿] 移除提示失败: {ex.Message}");
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[等级补偿] 显示补偿通知失败: {ex.Message}");
            }
        }

        // 清空单个玩家的所有记录
        private void CleanupPlayerRecords(string userId)
        {
            try
            {
                // 安全地清理hint记录
            if (playerHints.ContainsKey(userId))
                {
                    try
                    {
                        var hint = playerHints[userId];
                        if (hint != null && playerDisplays.ContainsKey(userId))
                        {
                            var playerDisplay = playerDisplays[userId];
                            if (playerDisplay != null)
                            {
                                playerDisplay.RemoveHint(hint);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[清理记录] 清理hint失败: {ex.Message}");
                    }
                    finally
            {
                playerHints.Remove(userId);
                    }
                }

                // 清理PlayerDisplay对象
                if (playerDisplays.ContainsKey(userId))
                {
                    playerDisplays.Remove(userId);
            }
            
            // 清理观战记录
            if (lastSpectatedPlayers.ContainsKey(userId))
            {
                lastSpectatedPlayers.Remove(userId);
            }

            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[清理记录] 清理玩家记录失败: {ex.Message}");
            }
        }

        private void StopPlayerDisplay(Player player)
        {
            if (player == null) return;

            string userId = player.UserId;
            if (string.IsNullOrEmpty(userId)) return;

            if (playerDisplayCoroutines.ContainsKey(userId))
            {
                Timing.KillCoroutines(playerDisplayCoroutines[userId]);
                playerDisplayCoroutines.Remove(userId);
            }

            // 清空所有相关记录
            CleanupPlayerRecords(userId);
        }
        
        private IEnumerator<float> PlayerDisplayCoroutine(Player player)
        {
            string userId = player.UserId;
            PlayerDisplay playerDisplay = null;
            int timeoutCounter = 0; // 超时计数器
            const int maxTimeout = 3000; // 5分钟超时（3000次 * 0.1秒 = 300秒）
            
            while (player != null && !string.IsNullOrEmpty(player.UserId))
            {
                try
                {
                    // 检查玩家状态
                    if (string.IsNullOrEmpty(player.UserId))
                    {
                        LabApi.Features.Console.Logger.Error($"[等级显示] 玩家UserId为空，协程退出: {player.Nickname}");
                        break;
                    }

                    // 获取或创建PlayerDisplay对象
                    if (!playerDisplays.ContainsKey(userId))
                    {
                        playerDisplay = PlayerDisplay.Get(player);
                        if (playerDisplay != null)
                        {
                        playerDisplays[userId] = playerDisplay;
                            LabApi.Features.Console.Logger.Info($"[等级显示] 创建PlayerDisplay成功: {player.Nickname}");
                        }
                        else
                        {
                            LabApi.Features.Console.Logger.Error($"[等级显示] PlayerDisplay.Get返回null: {player.Nickname}");
                        }
                    }
                    else
                    {
                        playerDisplay = playerDisplays[userId];
                    }
                    
                    if (playerDisplay != null)
                    {
                        // 如果是观战状态，检测观战目标变化
                    if (!player.IsAlive)
                    {
                        DetectSpectatedPlayerChange(player);
                    }
                    
                        // 获取要显示的目标玩家
                        Player targetPlayer = GetDisplayTarget(player);
                        if (targetPlayer != null)
                        {
                            string displayText = GetPlayerDisplayText(targetPlayer);
                    if (!string.IsNullOrEmpty(displayText))
                    {
                                // 检查是否需要更新hint（避免重复创建相同内容）
                                bool needsUpdate = true;
                        if (playerHints.ContainsKey(userId))
                        {
                                    var existingHint = playerHints[userId];
                                    if (existingHint != null && existingHint.Text == displayText)
                                    {
                                        needsUpdate = false; // 内容相同，不需要更新
                                    }
                                }

                                if (needsUpdate)
                                {
                                    // 安全地移除旧的hint
                                    if (playerHints.ContainsKey(userId))
                                    {
                                        try
                                        {
                                            var oldHint = playerHints[userId];
                                            if (oldHint != null)
                                            {
                                                playerDisplay.RemoveHint(oldHint);
                                            }
                                            playerHints.Remove(userId);
                                        }
                                        catch (Exception ex)
                                        {
                                            LabApi.Features.Console.Logger.Error($"[Hint删除] 移除旧hint失败: {ex.Message}");
                                        }
                                    }

                            // 创建新的hint
                                    try
                                    {
                                        Hint hint = new Hint
                            {
                                Text = displayText,
                                FontSize = 32,
                                YCoordinate = 1050,
                                Alignment = HintAlignment.Center
                            };

                                        // 添加到PlayerDisplay
                                        playerDisplay.AddHint(hint);
                                        playerHints[userId] = hint;
                                    }
                                    catch (Exception ex)
                                    {
                                        LabApi.Features.Console.Logger.Error($"[Hint添加] 添加新hint失败: {ex.Message}");
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[常亮显示] 错误: {ex.Message}");
                }
                
                // 增加超时计数器
                timeoutCounter++;
                if (timeoutCounter >= maxTimeout)
                {
                    LabApi.Features.Console.Logger.Error($"[等级显示] 协程超时，自动停止: {userId}");
                    break; // 超时退出
                }
                
                yield return Timing.WaitForSeconds(0.1f);
            }

            // 协程退出时的调试信息
            if (player == null)
            {
                LabApi.Features.Console.Logger.Error($"[等级显示] 协程退出：玩家对象为null");
            }
            else if (string.IsNullOrEmpty(player.UserId))
            {
                LabApi.Features.Console.Logger.Error($"[等级显示] 协程退出：玩家UserId为空 - {player.Nickname}");
            }
            else
            {
                LabApi.Features.Console.Logger.Error($"[等级显示] 协程退出：未知原因 - {player.Nickname}");
            }
        }

        // 获取要显示的目标玩家
        private Player GetDisplayTarget(Player player)
        {
            if (player == null) return null;

            if (player.IsAlive)
            {
                // 存活时显示自己
                return player;
            }
            else
            {
                // 死亡时显示观战目标
                Player spectatedPlayer = GetSpectatedPlayer(player);
                return spectatedPlayer ?? player; // 如果没有观战目标，显示自己
            }
        }
        
        private string GetPlayerDisplayText(Player player)
        {
            if (player == null) return "";
            
            string playerName = player.Nickname;
            string serverName = "<color=#00FFFF>咕咕嘎嘎服务器</color>";
            
                string userId = player.UserId;
                if (!string.IsNullOrEmpty(userId))
                {
                    var levelData = GetPlayerLevelData(userId);
                    int level = CalculateLevel(levelData.Experience);
                    string levelName = GetLevelName(level);
                    string roleName = GetRoleDisplayName(player);
                    
                // 检查是否为VIP玩家
                if (IsVip(player))
                {
                    // VIP显示格式：<b><color=yellow>名字|等级|扮演角色|VIP</color></b>
                    return $"<size=20><b><color=yellow>{playerName}|LV{level} <color=#FF0000>[VIP {levelName}]</color>|{roleName}|<color=#FF1493>咕咕嘎嘎服务器</color></color></b></size>";
            }
            else
            {
                    // 正常人显示格式：名字|等级|扮演角色|咕咕嘎嘎服务器
                    return $"<size=20><color=#7FFF00>{playerName}</color>|LV{level} {levelName}|{roleName}|{serverName}|Q群：765339397</size>";
                }
            }
            
            return "";
        }
        
        private Player GetSpectatedPlayer(Player spectator)
        {
            if (spectator == null) return null;
            
            string spectatorId = spectator.UserId;
            if (string.IsNullOrEmpty(spectatorId)) return null;
            
            // 尝试获取最近观战的玩家
            if (lastSpectatedPlayers.ContainsKey(spectatorId))
            {
                Player lastSpectated = lastSpectatedPlayers[spectatorId];
                if (lastSpectated != null && lastSpectated.IsAlive)
                {
                    return lastSpectated;
                }
            }
            
            // 如果没有观战记录或观战目标已死亡，选择第一个存活的玩家
            var alivePlayers = Player.List.Where(p => p.IsAlive && p != spectator).ToList();
            if (alivePlayers.Count > 0)
            {
                Player targetPlayer = alivePlayers[0];
                lastSpectatedPlayers[spectatorId] = targetPlayer;
                return targetPlayer;
            }
            
            return null;
        }
        
        // 更新观战目标的方法（可以在玩家切换观战目标时调用）
        public void UpdateSpectatedPlayer(Player spectator, Player target)
        {
            if (spectator == null || target == null) return;
            
            string spectatorId = spectator.UserId;
            if (!string.IsNullOrEmpty(spectatorId))
            {
                lastSpectatedPlayers[spectatorId] = target;
            }
        }
        
        // 自动检测观战目标变化的方法
        private void DetectSpectatedPlayerChange(Player spectator)
        {
            if (spectator == null || spectator.IsAlive) return;
            
            string spectatorId = spectator.UserId;
            if (string.IsNullOrEmpty(spectatorId)) return;
            
            // 获取所有存活的玩家
            var alivePlayers = Player.List.Where(p => p.IsAlive && p != spectator).ToList();
            if (alivePlayers.Count == 0) return;
            
            // 尝试通过反射检测观战目标
            Player detectedTarget = TryDetectSpectatedPlayerByReflection(spectator, alivePlayers);
            
            if (detectedTarget != null)
            {
                // 如果检测到新的观战目标，更新记录
                if (!lastSpectatedPlayers.ContainsKey(spectatorId) || 
                    lastSpectatedPlayers[spectatorId] != detectedTarget)
                {
                    lastSpectatedPlayers[spectatorId] = detectedTarget;
                    //LabApi.Features.Console.Logger.Info($"[观战检测] 玩家 {spectator.Nickname} 正在观战 {detectedTarget.Nickname}");
                }
            }
            else
            {
                // 如果无法检测到观战目标，使用默认逻辑
                if (lastSpectatedPlayers.ContainsKey(spectatorId))
                {
                    Player currentTarget = lastSpectatedPlayers[spectatorId];
                    if (currentTarget == null || !currentTarget.IsAlive)
                    {
                        // 选择下一个存活玩家
                        Player nextTarget = alivePlayers[0];
                        lastSpectatedPlayers[spectatorId] = nextTarget;
                        LabApi.Features.Console.Logger.Info($"[观战切换] 观战目标死亡，切换到 {nextTarget.Nickname}");
                    }
                }
                else
                {
                    // 如果没有观战记录，选择第一个存活玩家
                    lastSpectatedPlayers[spectatorId] = alivePlayers[0];
                    LabApi.Features.Console.Logger.Info($"[观战初始化] 开始观战 {alivePlayers[0].Nickname}");
                }
            }
        }

        
        // 清理常亮显示系统数据
        private void CleanupPlayerDisplaySystem()
        {
            try
            {
                // 停止所有玩家的显示协程
                foreach (var coroutine in playerDisplayCoroutines.Values)
                {
                    Timing.KillCoroutines(coroutine);
                }
                playerDisplayCoroutines.Clear();

                // 安全地清理所有hint
                foreach (var kvp in playerHints.ToList())
                {
                    try
                    {
                        var hint = kvp.Value;
                        if (hint != null && playerDisplays.ContainsKey(kvp.Key))
                        {
                            var playerDisplay = playerDisplays[kvp.Key];
                            if (playerDisplay != null)
                            {
                                playerDisplay.RemoveHint(hint);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[清理系统] 清理hint失败: {ex.Message}");
                    }
                }
                
                // 清理PlayerDisplay对象
                playerDisplays.Clear();
                
                // 清理hint记录
                playerHints.Clear();
                
                // 清理观战记录
                lastSpectatedPlayers.Clear();
                
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[常亮显示] 清理数据时出错: {ex.Message}");
            }
        }

        // 逐个启动等级显示，避免同时启动大量协程
        private void StartPlayerDisplaySequentially(List<Player> players, int currentIndex)
        {
            if (currentIndex >= players.Count) return;

            var player = players[currentIndex];
            if (player != null && !string.IsNullOrEmpty(player.UserId))
            {
                try
                {
                    StartPlayerDisplay(player);
                }
                catch (Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[等级显示] 启动玩家 {player.Nickname} 等级显示失败: {ex.Message}");
                }
            }

            // 延迟0.1秒后启动下一个玩家，避免同时启动大量协程
            Timing.CallDelayed(0.1f, () => {
                StartPlayerDisplaySequentially(players, currentIndex + 1);
            });
        }
        
        // 尝试通过反射检测LabAPI Player类的观战相关属性
        private Player TryDetectSpectatedPlayerByReflection(Player spectator, List<Player> alivePlayers)
        {
            try
            {
                // 通过反射获取Player类的所有属性
                var playerType = spectator.GetType();
                var properties = playerType.GetProperties();
                
                // 查找可能的观战相关属性
                foreach (var prop in properties)
                {
                    var propName = prop.Name.ToLower();
                    if (propName.Contains("spectat") || propName.Contains("observe") || 
                        propName.Contains("target") || propName.Contains("follow"))
                    {
                        try
                        {
                            var value = prop.GetValue(spectator);
                            if (value is Player targetPlayer && alivePlayers.Contains(targetPlayer))
                            {
                                //LabApi.Features.Console.Logger.Info($"[观战检测] 通过属性 {prop.Name} 检测到观战目标: {targetPlayer.Nickname}");
                                return targetPlayer;
                            }
                        }
                        catch
                        {
                            // 忽略无法访问的属性
                        }
                    }
                }
                
                // 查找可能的观战相关字段
                var fields = playerType.GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                foreach (var field in fields)
                {
                    var fieldName = field.Name.ToLower();
                    if (fieldName.Contains("spectat") || fieldName.Contains("observe") || 
                        fieldName.Contains("target") || fieldName.Contains("follow"))
                    {
                        try
                        {
                            var value = field.GetValue(spectator);
                            if (value is Player targetPlayer && alivePlayers.Contains(targetPlayer))
                            {
                                //LabApi.Features.Console.Logger.Info($"[观战检测] 通过字段 {field.Name} 检测到观战目标: {targetPlayer.Nickname}");
                                return targetPlayer;
                            }
                        }
                        catch
                        {
                            // 忽略无法访问的字段
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[观战检测] 反射检测失败: {ex.Message}");
            }
            
            return null;
        }

        // ==================== 队友数量显示系统 ====================
        
        // 启动队友数量显示
        private void StartTeammateCountDisplay(Player player)
        {
            if (player == null) return;
            
            string userId = player.UserId;
            if (string.IsNullOrEmpty(userId)) return;
            
            try
            {
                // 停止旧的协程
                StopTeammateCountDisplay(player);
                
                // 启动新的协程
                CoroutineHandle handle = Timing.RunCoroutine(TeammateCountDisplayCoroutine(player), $"TeammateCount_{userId}");
                teammateCountCoroutines[userId] = handle;
                
                LabApi.Features.Console.Logger.Info($"[队友数量] 启动队友数量显示: {player.Nickname}");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[队友数量] 启动显示失败: {ex.Message}");
            }
        }
        
        // 停止队友数量显示
        private void StopTeammateCountDisplay(Player player)
        {
            if (player == null) return;
            
            string userId = player.UserId;
            if (string.IsNullOrEmpty(userId)) return;
            
            try
            {
                // 停止协程
                if (teammateCountCoroutines.ContainsKey(userId))
                {
                    Timing.KillCoroutines(teammateCountCoroutines[userId]);
                    teammateCountCoroutines.Remove(userId);
                }
                
                // 移除Hint
                if (teammateCountHints.ContainsKey(userId))
                {
                    var hint = teammateCountHints[userId];
                    if (hint != null && playerDisplays.ContainsKey(userId))
                    {
                        var playerDisplay = playerDisplays[userId];
                        if (playerDisplay != null)
                        {
                            playerDisplay.RemoveHint(hint);
                        }
                    }
                    teammateCountHints.Remove(userId);
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[队友数量] 停止显示失败: {ex.Message}");
            }
        }
        
        // 队友数量显示协程
        private IEnumerator<float> TeammateCountDisplayCoroutine(Player player)
        {
            string userId = player.UserId;
            PlayerDisplay playerDisplay = null;
            
            while (player != null && !string.IsNullOrEmpty(player.UserId))
            {
                try
                {
                    // 获取PlayerDisplay对象
                    if (!playerDisplays.ContainsKey(userId))
                    {
                        playerDisplay = PlayerDisplay.Get(player);
                        if (playerDisplay != null)
                        {
                            playerDisplays[userId] = playerDisplay;
                        }
                    }
                    else
                    {
                        playerDisplay = playerDisplays[userId];
                    }
                    
                    if (playerDisplay != null && player.IsAlive)
                    {
                        // 获取队友数量文本
                        string teammateText = GetTeammateCountText(player);
                        
                        if (!string.IsNullOrEmpty(teammateText))
                        {
                            // 检查是否需要更新
                            bool needsUpdate = true;
                            if (teammateCountHints.ContainsKey(userId))
                            {
                                var existingHint = teammateCountHints[userId];
                                if (existingHint != null && existingHint.Text == teammateText)
                                {
                                    needsUpdate = false;
                                }
                            }
                            
                            if (needsUpdate)
                            {
                                // 移除旧Hint
                                if (teammateCountHints.ContainsKey(userId))
                                {
                                    var oldHint = teammateCountHints[userId];
                                    if (oldHint != null)
                                    {
                                        playerDisplay.RemoveHint(oldHint);
                                    }
                                    teammateCountHints.Remove(userId);
                                }
                                
                                // 创建新Hint
                                Hint hint = new Hint
                                {
                                    Text = teammateText,
                                    FontSize = 26,  // 增大字体
                                    YCoordinate = 850,  // 左下角位置
                                    Alignment = HintAlignment.Left
                                };
                                
                                playerDisplay.AddHint(hint);
                                teammateCountHints[userId] = hint;
                            }
                        }
                    }
                    else if (!player.IsAlive)
                    {
                        // 玩家死亡时移除显示
                        if (teammateCountHints.ContainsKey(userId))
                        {
                            var hint = teammateCountHints[userId];
                            if (hint != null && playerDisplay != null)
                            {
                                playerDisplay.RemoveHint(hint);
                            }
                            teammateCountHints.Remove(userId);
                        }
                    }
                }
                catch (Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[队友数量] 协程错误: {ex.Message}");
                }
                
                yield return Timing.WaitForSeconds(1f); // 每1秒更新一次
            }
            
            // 清理
            StopTeammateCountDisplay(player);
        }
        
        // 获取队友数量文本
        private string GetTeammateCountText(Player player)
        {
            if (player == null || !player.IsAlive) return "";
            
            try
            {
                RoleTypeId role = player.Role;
                List<string> lines = new List<string>();
                
                // D级人员
                if (role == RoleTypeId.ClassD)
                {
                    int classDCount = Player.List.Count(p => p.IsAlive && p.Role == RoleTypeId.ClassD);
                    int chaosCount = Player.List.Count(p => p.IsAlive && (
                        p.Role == RoleTypeId.ChaosConscript ||
                        p.Role == RoleTypeId.ChaosMarauder ||
                        p.Role == RoleTypeId.ChaosRepressor ||
                        p.Role == RoleTypeId.ChaosRifleman
                    ));
                    
                    lines.Add("<color=#FF8C00>【队友情况】</color>");
                    lines.Add($"<color=#FF8000>D级人员: {classDCount}</color>");
                    lines.Add($"<color=#00FF00>混沌分裂者: {chaosCount}</color>");
                }
                // 科学家
                else if (role == RoleTypeId.Scientist)
                {
                    int scientistCount = Player.List.Count(p => p.IsAlive && p.Role == RoleTypeId.Scientist);
                    int ntfCount = Player.List.Count(p => p.IsAlive && (
                        p.Role == RoleTypeId.NtfCaptain ||
                        p.Role == RoleTypeId.NtfPrivate ||
                        p.Role == RoleTypeId.NtfSergeant ||
                        p.Role == RoleTypeId.NtfSpecialist
                    ));
                    int facilityCount = Player.List.Count(p => p.IsAlive && p.Role == RoleTypeId.FacilityGuard);
                    
                    lines.Add("<color=#0096FF>【队友情况】</color>");
                    lines.Add($"<color=#FFFF00>科学家: {scientistCount}</color>");
                    lines.Add($"<color=#0096FF>设施警卫: {facilityCount}</color>");
                    lines.Add($"<color=#0096FF>九尾狐: {ntfCount}</color>");
                }
                // 设施警卫
                else if (role == RoleTypeId.FacilityGuard)
                {
                    int scientistCount = Player.List.Count(p => p.IsAlive && p.Role == RoleTypeId.Scientist);
                    int ntfCount = Player.List.Count(p => p.IsAlive && (
                        p.Role == RoleTypeId.NtfCaptain ||
                        p.Role == RoleTypeId.NtfPrivate ||
                        p.Role == RoleTypeId.NtfSergeant ||
                        p.Role == RoleTypeId.NtfSpecialist
                    ));
                    int facilityCount = Player.List.Count(p => p.IsAlive && p.Role == RoleTypeId.FacilityGuard);
                    
                    lines.Add("<color=#0096FF>【队友情况】</color>");
                    lines.Add($"<color=#FFFF00>科学家: {scientistCount}</color>");
                    lines.Add($"<color=#0096FF>设施警卫: {facilityCount}</color>");
                    lines.Add($"<color=#0096FF>九尾狐: {ntfCount}</color>");
                }
                // 九尾狐
                else if (role == RoleTypeId.NtfCaptain || role == RoleTypeId.NtfPrivate || 
                         role == RoleTypeId.NtfSergeant || role == RoleTypeId.NtfSpecialist)
                {
                    int scientistCount = Player.List.Count(p => p.IsAlive && p.Role == RoleTypeId.Scientist);
                    int ntfCount = Player.List.Count(p => p.IsAlive && (
                        p.Role == RoleTypeId.NtfCaptain ||
                        p.Role == RoleTypeId.NtfPrivate ||
                        p.Role == RoleTypeId.NtfSergeant ||
                        p.Role == RoleTypeId.NtfSpecialist
                    ));
                    int facilityCount = Player.List.Count(p => p.IsAlive && p.Role == RoleTypeId.FacilityGuard);
                    
                    lines.Add("<color=#0096FF>【队友情况】</color>");
                    lines.Add($"<color=#FFFF00>科学家: {scientistCount}</color>");
                    lines.Add($"<color=#0096FF>设施警卫: {facilityCount}</color>");
                    lines.Add($"<color=#0096FF>九尾狐: {ntfCount}</color>");
                }
                // 混沌分裂者
                else if (role == RoleTypeId.ChaosConscript || role == RoleTypeId.ChaosMarauder || 
                         role == RoleTypeId.ChaosRepressor || role == RoleTypeId.ChaosRifleman)
                {
                    int classDCount = Player.List.Count(p => p.IsAlive && p.Role == RoleTypeId.ClassD);
                    int chaosCount = Player.List.Count(p => p.IsAlive && (
                        p.Role == RoleTypeId.ChaosConscript ||
                        p.Role == RoleTypeId.ChaosMarauder ||
                        p.Role == RoleTypeId.ChaosRepressor ||
                        p.Role == RoleTypeId.ChaosRifleman
                    ));
                    
                    lines.Add("<color=#00FF00>【队友情况】</color>");
                    lines.Add($"<color=#FF8000>D级人员: {classDCount}</color>");
                    lines.Add($"<color=#00FF00>混沌分裂者: {chaosCount}</color>");
                }
                // SCP
                else if (IsScpRole(role))
                {
                    // 统计所有SCP
                    int scpCount = Player.List.Count(p => p.IsAlive && IsScpRole(p.Role));
                    
                    // 检查SCP-CN-X
                    bool cnxAlive = Player.List.Any(p => p.IsAlive && cnxPlayerIds.Contains(p.PlayerId));
                    
                    // 检查友利奈绪
                    var exiledPlugin = GetExiledPluginInstance();
                    bool yuriNaoAlive = false;
                    if (exiledPlugin != null)
                    {
                        yuriNaoAlive = Player.List.Any(p => p.IsAlive && IsYuriNao(p));
                    }
                    
                    lines.Add("<color=#FF0000>【队友情况】</color>");
                    lines.Add($"<color=#FF0000>SCP存活: {scpCount}</color>");
                    
                    if (cnxAlive)
                    {
                        lines.Add($"<color=#FF0000>SCP-CN-X: 存活</color>");
                    }
                    
                    if (yuriNaoAlive)
                    {
                        lines.Add($"<color=#FFFF00>友利奈绪: 存活</color>");
                    }
                }
                // 教程角色（友利奈绪、SCP-CN-X或SCP-999）
                else if (role == RoleTypeId.Tutorial)
                {
                    // 检查是否是SCP-CN-X（使用准确的ID判断）
                    bool isCnx = IsCnx(player);
                    
                    // 检查是否是SCP-999（使用准确的ID判断）
                    bool isScp999 = IsScp999(player);
                    
                    // 检查是否是友利奈绪（使用准确的ID判断）
                    var exiledPlugin = GetExiledPluginInstance();
                    bool isYuri = exiledPlugin != null && IsYuriNao(player);
                    
                    if (isCnx || isYuri || isScp999)
                    {
                        // SCP-999显示全阵营信息
                        if (isScp999)
                        {
                            // 统计各阵营数量
                            int scpCount = Player.List.Count(p => p.IsAlive && IsScpRole(p.Role));
                            int classDCount = Player.List.Count(p => p.IsAlive && p.Role == RoleTypeId.ClassD);
                            int scientistCount = Player.List.Count(p => p.IsAlive && p.Role == RoleTypeId.Scientist);
                            int facilityCount = Player.List.Count(p => p.IsAlive && p.Role == RoleTypeId.FacilityGuard);
                            int ntfCount = Player.List.Count(p => p.IsAlive && (
                                p.Role == RoleTypeId.NtfCaptain ||
                                p.Role == RoleTypeId.NtfPrivate ||
                                p.Role == RoleTypeId.NtfSergeant ||
                                p.Role == RoleTypeId.NtfSpecialist
                            ));
                            int chaosCount = Player.List.Count(p => p.IsAlive && (
                                p.Role == RoleTypeId.ChaosConscript ||
                                p.Role == RoleTypeId.ChaosMarauder ||
                                p.Role == RoleTypeId.ChaosRepressor ||
                                p.Role == RoleTypeId.ChaosRifleman
                            ));
                            
                            // 检查特殊角色
                            bool cnxAlive = Player.List.Any(p => p.IsAlive && cnxPlayerIds.Contains(p.PlayerId));
                            bool yuriNaoAlive = false;
                            if (exiledPlugin != null)
                            {
                                yuriNaoAlive = Player.List.Any(p => p.IsAlive && IsYuriNao(p));
                            }
                            
                            lines.Add("<color=#FFA500>【SCP999|生命感知】</color>");
                            lines.Add($"<color=#FF0000>SCP: {scpCount}</color>");
                            lines.Add($"<color=#FF8000>D级人员: {classDCount}</color>");
                            lines.Add($"<color=#FFFF00>科学家: {scientistCount}</color>");
                            lines.Add($"<color=#0096FF>设施警卫: {facilityCount}</color>");
                            lines.Add($"<color=#0096FF>九尾狐: {ntfCount}</color>");
                            lines.Add($"<color=#00FF00>混沌分裂者: {chaosCount}</color>");
                            
                            if (cnxAlive)
                            {
                                lines.Add($"<color=#FF0000>SCP-CN-X: 存活</color>");
                            }
                            
                            if (yuriNaoAlive)
                            {
                                lines.Add($"<color=#FFFF00>友利奈绪: 存活</color>");
                            }
                        }
                        // SCP-CN-X或友利奈绪显示SCP阵营信息
                        else
                        {
                            // 统计所有SCP
                            int scpCount = Player.List.Count(p => p.IsAlive && IsScpRole(p.Role));
                            
                            // 检查SCP-CN-X
                            bool cnxAlive = Player.List.Any(p => p.IsAlive && cnxPlayerIds.Contains(p.PlayerId));
                            
                            // 检查友利奈绪
                            bool yuriNaoAlive = false;
                            if (exiledPlugin != null)
                            {
                                yuriNaoAlive = Player.List.Any(p => p.IsAlive && IsYuriNao(p));
                            }
                            
                            if (isCnx)
                            {
                                lines.Add("<color=#FF0000>【队友情况】</color>");
                            }
                            else
                            {
                                lines.Add("<color=#FFFF00>【队友情况】</color>");
                            }
                            
                            lines.Add($"<color=#FF0000>SCP存活: {scpCount}</color>");
                            
                            if (cnxAlive)
                            {
                                lines.Add($"<color=#FF0000>SCP-CN-X: 存活</color>");
                            }
                            
                            if (yuriNaoAlive)
                            {
                                lines.Add($"<color=#FFFF00>友利奈绪: 存活</color>");
                            }
                        }
                    }
                }
                
                return string.Join("\n", lines);
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[队友数量] 获取文本失败: {ex.Message}");
                return "";
            }
        }
        
        // 获取ExiledPlugin实例
        private object GetExiledPluginInstance()
        {
            try
            {
                var exiledPluginType = System.Type.GetType("ClassLibrary6.ExiledPlugin, ClassLibrary6");
                if (exiledPluginType != null)
                {
                    var instanceProperty = exiledPluginType.GetProperty("Instance", 
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    
                    if (instanceProperty != null)
                    {
                        return instanceProperty.GetValue(null);
                    }
                }
                
                return null;
            }
            catch
            {
                return null;
            }
        }
        
        // 清理队友数量显示系统
        private void CleanupTeammateCountSystem()
        {
            try
            {
                // 停止所有协程
                foreach (var coroutine in teammateCountCoroutines.Values)
                {
                    Timing.KillCoroutines(coroutine);
                }
                teammateCountCoroutines.Clear();
                
                // 清理所有Hint
                foreach (var userId in teammateCountHints.Keys.ToList())
                {
                    if (playerDisplays.ContainsKey(userId))
                    {
                        var playerDisplay = playerDisplays[userId];
                        var hint = teammateCountHints[userId];
                        
                        if (playerDisplay != null && hint != null)
                        {
                            playerDisplay.RemoveHint(hint);
                        }
                    }
                }
                teammateCountHints.Clear();
                
                LabApi.Features.Console.Logger.Info("[队友数量] 已清理所有队友数量显示");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[队友数量] 清理失败: {ex.Message}");
            }
        }


        // -------------------- 管理员指令处理 --------------------
        
        private void OnCommandExecuting(object sender, EventArgs ev)
        {
            try
            {
                // 暂时注释掉命令处理，等待正确的参数类型
                // TODO: 实现管理员指令 xt set [玩家编号]
                LabApi.Features.Console.Logger.Info("[小偷] 命令事件被触发，但参数类型需要修正");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[管理员指令] 处理失败: {ex.Message}");
            }
        }

        // -------------------- 小偷角色实现 --------------------
        
        // 设置玩家为小偷
        private void SetPlayerAsThief(Player player)
        {
            // 如果"谁是内鬼"模式开启，阻止插件角色分配
            if (IsSSNGModeEnabled())
            {
                LabApi.Features.Console.Logger.Info($"[WelcomePlugin] 谁是内鬼模式已开启，阻止小偷角色分配: {player.Nickname}");
                return;
            }

            try
            {
                // 添加到小偷列表
                thiefPlayerIds.Add(player.PlayerId);
                
                // 初始化偷取物品记录
                if (!stolenItems.ContainsKey(player.PlayerId))
                {
                    stolenItems[player.PlayerId] = new List<ItemType>();
                }
                
                // 设置角色为设施警卫
                player.SetRole(RoleTypeId.FacilityGuard);
                
                // 设置血量
                player.MaxHealth = 120f;
                player.Health = 120f;
                
                // 删除所有物品并给予硬币和设施警卫卡
                player.ClearInventory();
                player.AddItem(ItemType.Coin);
                player.AddItem(ItemType.KeycardGuard);
                player.AddItem(ItemType.GunFSP9);

                
                
                // 设置称号
                player.GroupName = "小偷";
                player.GroupColor = "cyan";
                
                // 发送开局提示
                player.SendHint("\n \n \n \n \n \n \n \n \n \n \n \n \n \n <size=25>你是<color=#00FFFF>小偷</color>，抛出硬币可偷取附近随机玩家的一件物品</size>", 80f);
                
                LabApi.Features.Console.Logger.Info($"[小偷] 玩家 {player.Nickname} 被设置为小偷");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[小偷] 设置失败: {ex.Message}");
            }
        }
        
        // 检查玩家是否为小偷
        private bool IsThief(Player player)
        {
            return thiefPlayerIds.Contains(player.PlayerId);
        }
        
        // 显示HSM hint给玩家
        private void ShowThiefHint(Player player, string text, float duration = 3f, bool isStartupHint = false)
        {
            try
            {
                if (player == null || string.IsNullOrEmpty(player.UserId)) return;
                
                string userId = player.UserId;
                
                // 获取或创建PlayerDisplay
                PlayerDisplay playerDisplay = null;
                if (playerDisplays.ContainsKey(userId))
                {
                    playerDisplay = playerDisplays[userId];
                }
                else
                {
                    playerDisplay = PlayerDisplay.Get(player);
                    if (playerDisplay != null)
                    {
                        playerDisplays[userId] = playerDisplay;
                    }
                }
                
                if (playerDisplay != null)
                {
                    // 移除旧的hint
                    if (thiefHints.ContainsKey(userId))
                    {
                        try
                        {
                            var oldHint = thiefHints[userId];
                            if (oldHint != null)
                            {
                                playerDisplay.RemoveHint(oldHint);
                            }
                            thiefHints.Remove(userId);
                        }
                        catch (Exception ex)
                        {
                            LabApi.Features.Console.Logger.Error($"[小偷Hint] 移除旧hint失败: {ex.Message}");
                        }
                    }
                    
                    // 创建新的hint
                    try
                    {
                        Hint hint = new Hint
                        {
                            Text = text,
                            FontSize = 28,
                            Alignment = HintAlignment.Center
                        };
                        
                        // 只有开局介绍才设置Y坐标
                        if (isStartupHint)
                        {
                            hint.YCoordinate = 1050;
                        }
                        
                        // 添加到PlayerDisplay
                        playerDisplay.AddHint(hint);
                        thiefHints[userId] = hint;
                        
                        // 设置自动移除
                        if (duration > 0)
                        {
                            Timing.CallDelayed(duration, () =>
                            {
                                try
                                {
                                    if (thiefHints.ContainsKey(userId))
                                    {
                                        var hintToRemove = thiefHints[userId];
                                        if (hintToRemove != null && playerDisplay != null)
                                        {
                                            playerDisplay.RemoveHint(hintToRemove);
                                        }
                                        thiefHints.Remove(userId);
                                    }
                                }
                                catch (Exception ex)
                                {
                                    LabApi.Features.Console.Logger.Error($"[小偷Hint] 自动移除hint失败: {ex.Message}");
                                }
                            });
                        }
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[小偷Hint] 创建hint失败: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[小偷Hint] 显示hint失败: {ex.Message}");
            }
        }
        
        // 处理硬币抛出偷取机制
        private void HandleThiefCoinFlip(Player player)
        {
            try
            {
                if (IsThief(player))
                {
                    LabApi.Features.Console.Logger.Info($"[小偷] {player.Nickname} 抛出了硬币");
                    
                    // 获取附近5米内的玩家（排除特殊角色）
                    var nearbyPlayers = Player.List.Where(p => 
                        p != player && 
                        p.IsAlive && 
                        Vector3.Distance(p.Position, player.Position) <= 5f &&
                        !IsCnx(p) && // 排除SCP-CN-X
                        !IsScp076(p) && // 排除SCP-076-2
                        !IsScp999(p) // 排除SCP-999
                    ).ToList();
                    
                    if (nearbyPlayers.Count > 0)
                    {
                        // 随机选择一个玩家
                        var random = new System.Random();
                        var targetPlayer = nearbyPlayers[random.Next(nearbyPlayers.Count)];
                        
                        // 获取目标玩家的物品
                        var targetItems = targetPlayer.Items.ToList();
                        if (targetItems.Count > 0)
                        {
                            // 随机选择一个物品
                            var stolenItem = targetItems[random.Next(targetItems.Count)];
                            var stolenItemType = stolenItem.Type;
                            
                            // 删除目标玩家的物品
                            targetPlayer.RemoveItem(stolenItem);
                            
                            // 将物品添加到小偷身上
                            player.AddItem(stolenItemType);
                            
                            // 记录偷取的物品
                            if (!stolenItems.ContainsKey(player.PlayerId))
                            {
                                stolenItems[player.PlayerId] = new List<ItemType>();
                            }
                            stolenItems[player.PlayerId].Add(stolenItemType);
                            
                            // 发送提示消息
                            ShowThiefHint(targetPlayer, $"你的{stolenItemType}被小偷偷走了！", 3f);
                            ShowThiefHint(player, $"你把{targetPlayer.Nickname}的{stolenItemType}偷来了！", 3f);
                            
                            LabApi.Features.Console.Logger.Info($"[小偷] {player.Nickname} 偷取了 {targetPlayer.Nickname} 的 {stolenItemType}");
                        }
                        else
                        {
                            ShowThiefHint(player, "他已经被你榨干了", 2f);
                        }
                    }
                    else
                    {
                        ShowThiefHint(player, "你偷走了棍母的Keycard-O6？", 2f);
                    }
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[小偷] 硬币抛出处理失败: {ex.Message}");
            }
        }
        
        // 处理小偷无法丢弃硬币的限制
        private bool HandleThiefCoinDrop(Player player, Item item)
        {
            try
            {
                if (IsThief(player) && item.Type == ItemType.Coin)
                {
                    ShowThiefHint(player, "小偷无法丢弃硬币！", 2f);
                    return false; // 阻止丢弃
                }
                return true; // 允许丢弃
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[小偷] 丢弃物品处理失败: {ex.Message}");
                return true;
            }
        }
        
        
        
        // 开局随机选择设施警卫成为小偷
        private void SelectRandomThief()
        {
            try
            {
                var random = new System.Random();
                
                // 优先选择设施警卫
                var facilityGuards = Player.List.Where(p => p.Role == RoleTypeId.FacilityGuard).ToList();
                
                if (facilityGuards.Count > 0)
                {
                    // 随机选择一个设施警卫
                    var selectedGuard = facilityGuards[random.Next(facilityGuards.Count)];
                    SetPlayerAsThief(selectedGuard);
                    LabApi.Features.Console.Logger.Info($"[小偷] 随机选择了设施警卫 {selectedGuard.Nickname} 作为小偷");
                    return;
                }
                
                // 如果没有设施警卫，选择非SCP181、非小偷、非SCP520的D级人员
                var classDPlayers = Player.List.Where(p => 
                    p.Role == RoleTypeId.ClassD && 
                    !IsScp181(p) && // 排除SCP181
                    !IsThief(p) && // 排除小偷
                    !IsScp520(p) // 排除SCP520
                ).ToList();
                
                if (classDPlayers.Count > 0)
                {
                    // 随机选择一个D级人员
                    var selectedClassD = classDPlayers[random.Next(classDPlayers.Count)];
                    SetPlayerAsThief(selectedClassD);
                    LabApi.Features.Console.Logger.Info($"[小偷] 随机选择了D级人员 {selectedClassD.Nickname} 作为小偷");
                    return;
                }
                
                // 如果都没有，不刷新小偷
                LabApi.Features.Console.Logger.Info("[小偷] 没有合适的玩家，跳过小偷选择");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[小偷] 随机选择失败: {ex.Message}");
            }
        }
        
        // -------------------- SCP-520角色实现 --------------------
        
        // 检查玩家是否为SCP-520
        private bool IsScp520(Player player)
        {
            return scp520PlayerIds.Contains(player.PlayerId);
        }
        
        // 检查玩家是否为SCP-520的羁绊
        private bool IsScp520Bond(Player player)
        {
            return bondToScp520.ContainsKey(player.PlayerId);
        }
        
        // 设置玩家为SCP-520（公共方法，供管理员指令使用）
        public void SetPlayerAsScp520(Player player)
        {
            if (player == null) return;

            // 如果"谁是内鬼"模式开启，阻止插件角色分配
            if (IsSSNGModeEnabled())
            {
                LabApi.Features.Console.Logger.Info($"[WelcomePlugin] 谁是内鬼模式已开启，阻止SCP-520角色分配: {player.Nickname}");
                return;
            }

            try
            {
                // 添加到SCP-520列表
                scp520PlayerIds.Add(player.PlayerId);
                
                // 设置血量
                player.MaxHealth = 30f;
                player.Health = 30f;
                
                // 设置SCP-520体型缩放
                player.Scale = new Vector3(0.3f, 0.3f, 0.3f);
                
                // 删除所有物品并给予指定物品
                player.ClearInventory();
                player.AddItem(ItemType.Medkit); // 血包
                player.AddItem(ItemType.KeycardJanitor); // 清洁工卡
                player.AddItem(ItemType.Coin); // 硬币
                
                // 设置称号
                player.GroupName = "SCP-520";
                player.GroupColor = "yellow";
                
                // 延迟1秒后发送开局介绍
                Timing.CallDelayed(1f, () =>
                {
                    ShowScp520Hint(player, "\n \n \n \n \n \n \n \n \n \n \n \n \n \n \n \n \n \n \n \n \n <size=25>你是<color=yellow>SCP-520</color>，不可捡起任何物品，丢掉硬币选择距离最近的玩家作为羁绊</size>\n<size=25>和羁绊呆在一起可持续恢复血量与增加移速，羁绊死亡后需要短时间内再次寻找羁绊！ </size>", 80f);
                });
                
                LabApi.Features.Console.Logger.Info($"[SCP-520] 玩家 {player.Nickname} 被设置为SCP-520");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520] 设置失败: {ex.Message}");
            }
        }
        
        // 显示SCP-520的HSM hint
        private void ShowScp520Hint(Player player, string text, float duration = 3f)
        {
            try
            {
                if (player == null || string.IsNullOrEmpty(player.UserId)) return;
                
                string userId = player.UserId;
                
                // 获取或创建PlayerDisplay
                PlayerDisplay playerDisplay = null;
                if (playerDisplays.ContainsKey(userId))
                {
                    playerDisplay = playerDisplays[userId];
                }
                else
                {
                    playerDisplay = PlayerDisplay.Get(player);
                    if (playerDisplay != null)
                    {
                        playerDisplays[userId] = playerDisplay;
                    }
                }
                
                if (playerDisplay != null)
                {
                    // 移除旧的hint
                    if (scp520Hints.ContainsKey(userId))
                    {
                        try
                        {
                            var oldHint = scp520Hints[userId];
                            if (oldHint != null)
                            {
                                playerDisplay.RemoveHint(oldHint);
                            }
                            scp520Hints.Remove(userId);
                        }
                        catch (Exception ex)
                        {
                            LabApi.Features.Console.Logger.Error($"[SCP-520 Hint] 移除旧hint失败: {ex.Message}");
                        }
                    }
                    
                    // 创建新的hint
                    try
                    {
                        Hint hint = new Hint
                        {
                            Text = text,
                            FontSize = 28,
                            Alignment = HintAlignment.Center
                        };
                        
                        // 添加到PlayerDisplay
                        playerDisplay.AddHint(hint);
                        scp520Hints[userId] = hint;
                        
                        // 设置自动移除
                        if (duration > 0)
                        {
                            Timing.CallDelayed(duration, () =>
                            {
                                try
                                {
                                    if (scp520Hints.ContainsKey(userId))
                                    {
                                        var hintToRemove = scp520Hints[userId];
                                        if (hintToRemove != null && playerDisplay != null)
                                        {
                                            playerDisplay.RemoveHint(hintToRemove);
                                        }
                                        scp520Hints.Remove(userId);
                                    }
                                }
                                catch (Exception ex)
                                {
                                    LabApi.Features.Console.Logger.Error($"[SCP-520 Hint] 自动移除hint失败: {ex.Message}");
                                }
                            });
                        }
                    }
                    catch (Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[SCP-520 Hint] 创建hint失败: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520 Hint] 显示hint失败: {ex.Message}");
            }
        }
        
        // 开局随机选择SCP-520
        private void SelectRandomScp520()
        {
            try
            {
                var random = new System.Random();
                
                // 选择非SCP181、非小偷、非SCP520的D级人员
                var classDPlayers = Player.List.Where(p => 
                    p.Role == RoleTypeId.ClassD && 
                    !IsScp181(p) && // 排除SCP181
                    !IsThief(p) && // 排除小偷
                    !IsScp520(p) // 排除SCP520
                ).ToList();
                
                if (classDPlayers.Count > 0)
                {
                    // 随机选择一个D级人员
                    var selectedClassD = classDPlayers[random.Next(classDPlayers.Count)];
                    SetPlayerAsScp520(selectedClassD);
                    LabApi.Features.Console.Logger.Info($"[SCP-520] 随机选择了D级人员 {selectedClassD.Nickname} 作为SCP-520");
                }
                else
                {
                    LabApi.Features.Console.Logger.Info("[SCP-520] 没有合适的D级人员，跳过SCP-520选择");
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520] 随机选择失败: {ex.Message}");
            }
        }
        
        // 开局随机选择驯龙高手
        private void SelectRandomDragonMaster()
        {
            try
            {
                // 检查在线玩家数量
                int playerCount = Player.List.Count(p => p != null && p.IsAlive);
                
                if (playerCount < 8)
                {
                    LabApi.Features.Console.Logger.Info($"[驯龙高手] 玩家人数不足({playerCount}/8)，取消驯龙高手分配");
                    return;
                }
                
                var random = new System.Random();
                
                // 选择非插件角色的D级人员
                var classDPlayers = Player.List.Where(p => 
                    p.Role == RoleTypeId.ClassD && 
                    !IsScp181(p) && // 排除SCP181
                    !IsThief(p) && // 排除小偷
                    !IsScp520(p) && // 排除SCP520
                    !IsDragonMaster(p) // 排除驯龙高手
                ).ToList();
                
                if (classDPlayers.Count > 0)
                {
                    // 随机选择一个D级人员
                    var selectedClassD = classDPlayers[random.Next(classDPlayers.Count)];
                    AssignDragonMaster(selectedClassD);
                    LabApi.Features.Console.Logger.Info($"[驯龙高手] 随机选择了D级人员 {selectedClassD.Nickname} 作为驯龙高手");
                }
                else
                {
                    LabApi.Features.Console.Logger.Info("[驯龙高手] 没有合适的D级人员，跳过驯龙高手选择");
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[驯龙高手] 随机选择失败: {ex.Message}");
            }
        }
        
        // 处理SCP-520硬币丢弃羁绊选择
        private void HandleScp520CoinDrop(Player player)
        {
            try
            {
                if (IsScp520(player))
                {
                    LabApi.Features.Console.Logger.Info($"[SCP-520] {player.Nickname} 丢弃了硬币");
                    
                    // 获取附近10米内的玩家（排除自己、SCP-CN-X和SCP-999）
                    var nearbyPlayers = Player.List.Where(p => 
                        p != player && 
                        p.IsAlive && 
                        Vector3.Distance(p.Position, player.Position) <= 10f &&
                        !IsCnx(p) && 
                        !IsScp999(p)
                    ).ToList();
                    
                    if (nearbyPlayers.Count > 0)
                    {
                        // 停止之前的死亡倒计时协程（如果存在）
                        StopScp520DeathCountdown(player);
                        
                        // 随机选择一个玩家作为羁绊
                        var random = new System.Random();
                        var bondPlayer = nearbyPlayers[random.Next(nearbyPlayers.Count)];
                        
                        // 建立羁绊关系
                        scp520Bonds[player.PlayerId] = bondPlayer.PlayerId;
                        bondToScp520[bondPlayer.PlayerId] = player.PlayerId;
                        
                        // 提升血量上限
                        player.MaxHealth = 150f;
                        player.Health = Math.Min(player.Health, 150f);
                        bondPlayer.MaxHealth = 130f;
                        bondPlayer.Health = Math.Min(bondPlayer.Health, 130f);
                        
                        // 发送提示消息
                        ShowScp520Hint(player, $"你已选择{bondPlayer.Nickname}作为羁绊1", 5f);
                        ShowScp520Hint(bondPlayer, "SCP-520选择了你作为羁绊", 5f);
                        
                        // 启动距离监控协程
                        StartScp520DistanceMonitoring(player);
                        
                        // 只有选择成功才删除硬币
                        player.RemoveItem(ItemType.Coin);
                        
                        LabApi.Features.Console.Logger.Info($"[SCP-520] {player.Nickname} 选择了 {bondPlayer.Nickname} 作为羁绊");
                    }
                    else
                    {
                        ShowScp520Hint(player, "附近没有玩家可选择作为羁绊（SCP-CN-X和SCP-999无法成为羁绊）", 3f);
                    }
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520] 硬币丢弃处理失败: {ex.Message}");
            }
        }
        
        // 处理驯龙高手硬币丢弃召唤无牙仔
        private void HandleDragonMasterCoinDrop(Player player)
        {
            try
            {
                if (IsDragonMaster(player))
                {
                    LabApi.Features.Console.Logger.Info($"[驯龙高手] {player.Nickname} 丢弃了硬币");
                    
                    // 检查冷却时间
                    if (dragonMasterCooldowns.ContainsKey(player.PlayerId))
                    {
                        float lastUseTime = dragonMasterCooldowns[player.PlayerId];
                        if (UnityEngine.Time.time - lastUseTime < 80f)
                        {
                            float remainingTime = 80f - (UnityEngine.Time.time - lastUseTime);
                            player.SendHint($"技能冷却中，还需等待 {remainingTime:F1} 秒", 3f);
                            return;
                        }
                    }
                    
                    // 获取观察者列表
                    var spectators = Player.List.Where(p => 
                        p != player && 
                        p.Role == RoleTypeId.Spectator
                    ).ToList();
                    
                    if (spectators.Count >= 2)
                    {
                        // 随机选择2个观察者
                        var random = new System.Random();
                        var selectedSpectators = spectators.OrderBy(x => random.Next()).Take(2).ToList();
                        
                        // 召唤无牙仔
                        foreach (var spectator in selectedSpectators)
                        {
                            // 设置为教程角色
                            spectator.Role = RoleTypeId.Tutorial;
                            
                            // 延迟0.1秒后给角色功能
                            Timing.CallDelayed(0.1f, () =>
                            {
                                try
                                {
                                    AssignToothless(spectator);
                                    
                                    // 传送到驯龙高手附近
                                    var spawnPosition = player.Position;
                                    spawnPosition.y += 1f; // 稍微抬高
                                    spectator.Position = spawnPosition;
                                    
                                    spectator.SendHint("你被驯龙高手召唤为无牙仔！", 5f);
                                }
                                catch (System.Exception ex)
                                {
                                    LabApi.Features.Console.Logger.Error($"[驯龙高手] 召唤无牙仔失败: {ex.Message}");
                                }
                            });
                        }
                        
                        // 删除硬币并更新冷却时间
                        player.RemoveItem(ItemType.Coin);
                        dragonMasterCooldowns[player.PlayerId] = UnityEngine.Time.time;
                        
                        player.SendHint($"成功召唤了 {selectedSpectators.Count} 只无牙仔！", 3f);
                        LabApi.Features.Console.Logger.Info($"[驯龙高手] {player.Nickname} 召唤了 {selectedSpectators.Count} 只无牙仔");
                    }
                    else
                    {
                        player.SendHint($"没有足够的灵魂召唤 当前灵魂：[{spectators.Count}]/2", 3f);
                    }
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[驯龙高手] 硬币丢弃处理失败: {ex.Message}");
            }
        }
        
        // 启动SCP-520距离监控协程
        private void StartScp520DistanceMonitoring(Player scp520Player)
        {
            try
            {
                string userId = scp520Player.UserId;
                if (string.IsNullOrEmpty(userId)) return;
                
                // 停止之前的协程
                if (scp520Coroutines.ContainsKey(userId))
                {
                    Timing.KillCoroutines(scp520Coroutines[userId]);
                    scp520Coroutines.Remove(userId);
                }
                
                // 启动新的协程
                string coroutineId = $"Scp520Distance_{userId}";
                scp520Coroutines[userId] = Timing.RunCoroutine(Scp520DistanceMonitoringCoroutine(scp520Player), coroutineId);
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520] 启动距离监控失败: {ex.Message}");
            }
        }
        
        // SCP-520距离监控协程
        private IEnumerator<float> Scp520DistanceMonitoringCoroutine(Player scp520Player)
        {
            while (scp520Player != null && IsScp520(scp520Player) && scp520Player.IsAlive)
            {
                try
                {
                    if (scp520Bonds.ContainsKey(scp520Player.PlayerId))
                    {
                        int bondPlayerId = scp520Bonds[scp520Player.PlayerId];
                        var bondPlayer = Player.Get(bondPlayerId);
                        
                        if (bondPlayer != null && bondPlayer.IsAlive)
                        {
                            float distance = Vector3.Distance(scp520Player.Position, bondPlayer.Position);
                            
                            // 距离≤20米时，每秒回血2HP
                            if (distance <= 20f)
                            {
                                if (scp520Player.Health < scp520Player.MaxHealth)
                                {
                                    scp520Player.Health = Math.Min(scp520Player.Health + 0.2f, scp520Player.MaxHealth);
                                }
                                if (bondPlayer.Health < bondPlayer.MaxHealth)
                                {
                                    bondPlayer.Health = Math.Min(bondPlayer.Health + 0.2f, bondPlayer.MaxHealth);
                                    ShowScp520Hint(bondPlayer, "你感受到了来自Ta的安全感，正在持续回血", 1f);
                                }
                            }
                            
                            // 距离≤10米时，每50秒获得随机物品
                            if (distance <= 10f)
                            {
                                if (!scp520RewardTimers.ContainsKey(scp520Player.PlayerId))
                                {
                                    scp520RewardTimers[scp520Player.PlayerId] = 0f;
                                }
                                
                                scp520RewardTimers[scp520Player.PlayerId] += 0.1f;
                                
                                if (scp520RewardTimers[scp520Player.PlayerId] >= 50f)
                                {
                                    GiveRandomItemToScp520(scp520Player, bondPlayer);
                                    scp520RewardTimers[scp520Player.PlayerId] = 0f;
                                }
                            }
                        }
                        else
                        {
                            // 羁绊死亡，处理死亡逻辑
                            HandleScp520BondDeath(scp520Player);
                            break;
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[SCP-520] 距离监控协程错误: {ex.Message}");
                }
                
                yield return Timing.WaitForSeconds(0.1f);
            }
        }
        
        // 给SCP-520和羁绊随机物品
        private void GiveRandomItemToScp520(Player scp520Player, Player bondPlayer)
        {
            try
            {
                var random = new System.Random();
                var randomItems = new[]
                {
                    ItemType.Medkit,
                    ItemType.Adrenaline,
                    ItemType.GunCOM18,
                    ItemType.GunE11SR,
                    ItemType.GunAK,
                    ItemType.GunShotgun,
                    ItemType.GunRevolver,
                    ItemType.KeycardJanitor,
                    ItemType.KeycardScientist,
                    ItemType.KeycardZoneManager,
                    ItemType.KeycardGuard,
                    ItemType.KeycardFacilityManager,
                    ItemType.KeycardResearchCoordinator,
                    ItemType.KeycardContainmentEngineer,
                    ItemType.KeycardChaosInsurgency,
                    ItemType.KeycardO5,
                    ItemType.Radio,
                    ItemType.Flashlight,
                    ItemType.GrenadeHE,
                    ItemType.GrenadeFlash
                };
                
                var selectedItem = randomItems[random.Next(randomItems.Length)];
                
                // 给SCP-520物品
                scp520Player.AddItem(selectedItem);
                ShowScp520Hint(scp520Player, "你收到了来自羁绊的礼物", 3f);
                
                // 给羁绊物品
                bondPlayer.AddItem(selectedItem);
                ShowScp520Hint(bondPlayer, "你收到了来自羁绊的礼物", 3f);
                
                LabApi.Features.Console.Logger.Info($"[SCP-520] 给 {scp520Player.Nickname} 和 {bondPlayer.Nickname} 发放了 {selectedItem}");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520] 发放随机物品失败: {ex.Message}");
            }
        }
        
        // 处理SCP-520羁绊死亡
        private void HandleScp520BondDeath(Player scp520Player)
        {
            try
            {
                // 清理羁绊关系数据
                if (scp520Bonds.ContainsKey(scp520Player.PlayerId))
                {
                    int bondPlayerId = scp520Bonds[scp520Player.PlayerId];
                    scp520Bonds.Remove(scp520Player.PlayerId);
                    bondToScp520.Remove(bondPlayerId);
                }
                
                // 血量上限降低为30
                scp520Player.MaxHealth = 30f;
                scp520Player.Health = Math.Min(scp520Player.Health, 30f);
                
                // 清除背包并重新给予硬币
                scp520Player.ClearInventory();
                scp520Player.AddItem(ItemType.Coin);
                
                // 发送提示
                ShowScp520Hint(scp520Player, "羁绊已死亡！请在死亡前再次寻找新的羁绊！", 5f);
                
                // 启动持续扣血协程
                StartScp520DeathCountdown(scp520Player);
                
                LabApi.Features.Console.Logger.Info($"[SCP-520] {scp520Player.Nickname} 的羁绊死亡，开始死亡倒计时");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520] 处理羁绊死亡失败: {ex.Message}");
            }
        }
        
        // 停止SCP-520死亡倒计时
        private void StopScp520DeathCountdown(Player scp520Player)
        {
            try
            {
                string userId = scp520Player.UserId;
                if (string.IsNullOrEmpty(userId)) return;
                
                string coroutineId = $"Scp520Death_{userId}";
                Timing.KillCoroutines(coroutineId);
                
                LabApi.Features.Console.Logger.Info($"[SCP-520] 停止了 {scp520Player.Nickname} 的死亡倒计时");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520] 停止死亡倒计时失败: {ex.Message}");
            }
        }
        
        // 启动SCP-520死亡倒计时
        private void StartScp520DeathCountdown(Player scp520Player)
        {
            try
            {
                string userId = scp520Player.UserId;
                if (string.IsNullOrEmpty(userId)) return;
                
                string coroutineId = $"Scp520Death_{userId}";
                Timing.RunCoroutine(Scp520DeathCountdownCoroutine(scp520Player), coroutineId);
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520] 启动死亡倒计时失败: {ex.Message}");
            }
        }
        
        // SCP-520死亡倒计时协程
        private IEnumerator<float> Scp520DeathCountdownCoroutine(Player scp520Player)
        {
            while (scp520Player != null && IsScp520(scp520Player) && scp520Player.IsAlive)
            {
                try
                {
                    // 每秒扣除1HP
                    scp520Player.Health = Math.Max(scp520Player.Health - 1f, 0f);
                    
                    if (scp520Player.Health <= 0f)
                    {
                        scp520Player.Kill();
                        break;
                    }
                }
                catch (System.Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[SCP-520] 死亡倒计时协程错误: {ex.Message}");
                    break;
                }
                
                yield return Timing.WaitForSeconds(1f);
            }
        }

        // ==================== 角色检测系统 (从ExiledPlugin转移) ====================
        
        // 友利奈绪系统
        private HashSet<int> yuriNaoPlayerIds = new HashSet<int>(); // 跟踪友利奈绪玩家ID
        private Dictionary<int, float> yuriNaoCooldowns = new Dictionary<int, float>(); // 跟踪友利奈绪技能冷却时间
        private Dictionary<int, Vector3> yuriNaoLastPositions = new Dictionary<int, Vector3>(); // 跟踪友利奈绪上次位置
        
        // SCP-520系统 (虚弱状态)
        private HashSet<int> scp520WeakPlayerIds = new HashSet<int>(); // 跟踪SCP-520虚弱状态玩家ID

        // 启动角色检测系统
        private void StartRoleDetectionSystems()
        {
            // 启动SCP-CNX检测系统
            Timing.RunCoroutine(CnxDetectionCoroutine(), "CnxDetectionCoroutine");
            
            // 启动友利奈绪检测系统
            Timing.RunCoroutine(YuriNaoDetectionCoroutine(), "YuriNaoDetectionCoroutine");
            
            // 启动SCP-520虚弱状态检测系统
            Timing.RunCoroutine(Scp520WeakDetectionCoroutine(), "Scp520WeakDetectionCoroutine");
        }

        // SCP-CNX检测协程
        private IEnumerator<float> CnxDetectionCoroutine()
        {
            while (true)
            {
                yield return Timing.WaitForSeconds(0.5f); // 每0.5秒检查一次

                try
                {
                    // 检查所有在线玩家是否为SCP-CNX
                foreach (var player in Player.List)
                {
                    if (player != null && player.IsAlive)
                    {
                        HandleCnxDetection(player);
                    }
                }
                }
                catch (System.Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[SCP-CNX] 检测协程错误: {ex.Message}");
                }
            }
        }

        private void HandleCnxDetection(Player player)
        {
            try
            {
                // 检查是否是SCP-CNX
                bool isCnx = IsCnx(player);

                if (isCnx)
                {
                    // 如果不在记录中，添加到记录
                    if (!cnxPlayerIds.Contains(player.PlayerId))
                    {
                        cnxPlayerIds.Add(player.PlayerId);
                        LabApi.Features.Console.Logger.Info($"[SCP-CNX] 检测到SCP-CNX: {player.Nickname}");
                    }
                }
                else
                {
                    // 如果不是SCP-CNX，从记录中移除
                    if (cnxPlayerIds.Contains(player.PlayerId))
                    {
                        cnxPlayerIds.Remove(player.PlayerId);
                        LabApi.Features.Console.Logger.Info($"[SCP-CNX] SCP-CNX已移除: {player.Nickname}");
                    }
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-CNX] 检测处理错误: {ex.Message}");
            }
        }


        // 友利奈绪检测协程
        private IEnumerator<float> YuriNaoDetectionCoroutine()
        {
            while (true)
            {
                yield return Timing.WaitForSeconds(0.5f); // 每0.5秒检查一次

                try
                {
                    // 检查所有在线玩家是否为友利奈绪
                foreach (var player in Player.List)
                {
                    if (player != null && player.IsAlive)
                    {
                        HandleYuriNaoDetection(player);
                    }
                }
                }
                catch (System.Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[友利奈绪] 检测协程错误: {ex.Message}");
                }
            }
        }

        private void HandleYuriNaoDetection(Player player)
        {
            try
            {
                // 检查是否是友利奈绪（血量上限为250）
                bool isYuriNao = IsYuriNao(player);

                if (isYuriNao)
                {
                    // 如果不在记录中，添加到记录并显示开局介绍
                    if (!yuriNaoPlayerIds.Contains(player.PlayerId))
                    {
                        yuriNaoPlayerIds.Add(player.PlayerId);
                        ShowYuriNaoIntroduction(player);
                        LabApi.Features.Console.Logger.Info($"[友利奈绪] 检测到友利奈绪: {player.Nickname}");
                    }
                }
                else
                {
                    // 如果不是友利奈绪，从记录中移除
                    if (yuriNaoPlayerIds.Contains(player.PlayerId))
                    {
                        yuriNaoPlayerIds.Remove(player.PlayerId);
                        if (yuriNaoCooldowns.ContainsKey(player.PlayerId))
                        {
                            yuriNaoCooldowns.Remove(player.PlayerId);
                        }
                        LabApi.Features.Console.Logger.Info($"[友利奈绪] 友利奈绪已移除: {player.Nickname}");
                    }
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[友利奈绪] 检测处理错误: {ex.Message}");
            }
        }


        private void ShowYuriNaoIntroduction(Player player)
        {
            try
            {
                string introduction = "\n \n \n \n \n \n \n \n \n \n \n \n \n \n <size=25>你是<color=#FF0000>友利奈绪</color>，<b>抛出硬币可以获得隐身+SCP-207*4效果10秒</b>";
                player.SendHint(introduction, 10f);
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[友利奈绪] 显示介绍失败: {ex.Message}");
            }
        }

        // SCP-520虚弱状态检测协程
        private IEnumerator<float> Scp520WeakDetectionCoroutine()
        {
            while (true)
            {
                yield return Timing.WaitForSeconds(0.5f); // 每0.5秒检查一次

                try
                {
                    // 检查所有在线玩家是否为SCP-520虚弱状态
                foreach (var player in Player.List)
                {
                    if (player != null && player.IsAlive)
                    {
                        HandleScp520WeakDetection(player);
                    }
                }
                }
                catch (System.Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[SCP-520] 虚弱状态检测协程错误: {ex.Message}");
                }
            }
        }

        private void HandleScp520WeakDetection(Player player)
        {
            try
            {
                // 检查是否是SCP-520虚弱状态（血量上限为30）
                bool isScp520Weak = IsScp520Weak(player);

                if (isScp520Weak)
                {
                    // 如果不在记录中，添加到记录并应用效果
                    if (!scp520WeakPlayerIds.Contains(player.PlayerId))
                    {
                        scp520WeakPlayerIds.Add(player.PlayerId);
                        ApplyScp520WeakEffects(player);
                        LabApi.Features.Console.Logger.Info($"[SCP-520] 检测到SCP-520虚弱状态: {player.Nickname}");
                    }
                }
                else
                {
                    // 如果不是SCP-520虚弱状态，从记录中移除并恢复正常
                    if (scp520WeakPlayerIds.Contains(player.PlayerId))
                    {
                        scp520WeakPlayerIds.Remove(player.PlayerId);
                        RestoreScp520NormalEffects(player);
                        LabApi.Features.Console.Logger.Info($"[SCP-520] SCP-520虚弱状态已移除: {player.Nickname}");
                    }
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520] 虚弱状态检测处理错误: {ex.Message}");
            }
        }

        private bool IsScp520Weak(Player player)
        {
            if (player == null) return false;

            try
            {
                // 检查血量上限是否为30（SCP-520虚弱状态）
                if (player.IsAlive && player.MaxHealth == 30f)
                {
                    return true;
                }

                return false;
            }
            catch (System.Exception ex)
            {
                return false;
            }
        }

        private void ApplyScp520WeakEffects(Player player)
        {
            try
            {
                // 设置SCP-520虚弱状态体型缩放
                player.Scale = new Vector3(0.3f, 0.3f, 0.3f);

                // 启动SCP-207效果刷新协程
                StartScp520EffectRefresh(player);

                LabApi.Features.Console.Logger.Info($"[SCP-520] {player.Nickname} 进入虚弱状态，应用SCP-207x4效果和缩小模型");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520] 应用虚弱效果失败: {ex.Message}");
            }
        }

        // 启动SCP-520效果刷新协程
        private void StartScp520EffectRefresh(Player player)
        {
            try
            {
                string coroutineId = $"Scp520EffectRefresh_{player.PlayerId}";
                Timing.RunCoroutine(Scp520EffectRefreshCoroutine(player), coroutineId);
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520] 启动效果刷新协程失败: {ex.Message}");
            }
        }

        // SCP-520效果刷新协程
        private IEnumerator<float> Scp520EffectRefreshCoroutine(Player player)
        {
            while (player != null && player.IsAlive && scp520WeakPlayerIds.Contains(player.PlayerId))
            {
                try
                {
                    // 每1秒刷新SCP-207x4效果
                    if (player.TryGetEffect("Scp207", out var scp207Effect))
                    {
                        player.EnableEffect(scp207Effect, 4, 1f, true);
                    }
                }
                catch (System.Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[SCP-520] 效果刷新失败: {ex.Message}");
                }

                yield return Timing.WaitForSeconds(1f);
            }
        }

        private void RestoreScp520NormalEffects(Player player)
        {
            try
            {
                // 恢复SCP-520正常体型
                player.Scale = Vector3.one;

                // 停止效果刷新协程
                string coroutineId = $"Scp520EffectRefresh_{player.PlayerId}";
                Timing.KillCoroutines(coroutineId);

                LabApi.Features.Console.Logger.Info($"[SCP-520] {player.Nickname} 恢复正常体型并停止SCP-207效果");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[SCP-520] 停止效果失败: {ex.Message}");
            }
        }

        // 清理角色检测数据
        private void CleanupRoleDetectionData()
        {
            try
            {
                // 停止所有SCP-520效果刷新协程
                foreach (var playerId in scp520WeakPlayerIds)
                {
                    string coroutineId = $"Scp520EffectRefresh_{playerId}";
                    Timing.KillCoroutines(coroutineId);
                }

                // 清空所有角色检测相关数据
                cnxPlayerIds.Clear();
                yuriNaoPlayerIds.Clear();
                yuriNaoCooldowns.Clear();
                yuriNaoLastPositions.Clear();
                scp520WeakPlayerIds.Clear();

                LabApi.Features.Console.Logger.Info("[角色检测] 已清理所有角色检测数据");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[角色检测] 清理数据失败: {ex.Message}");
            }
        }

        // ==================== 无限体力系统 (从ExiledPlugin转移) ====================
        
        // 启动无限体力系统
        private void StartInfiniteStaminaSystem()
        {
            // 停止旧的协程（如果存在）
            Timing.KillCoroutines("InfiniteStaminaCoroutine");
            // 启动新的协程
            Timing.RunCoroutine(InfiniteStaminaCoroutine(), "InfiniteStaminaCoroutine");
        }

        private IEnumerator<float> InfiniteStaminaCoroutine()
        {
            while (true)
            {
                yield return Timing.WaitForSeconds(0.1f); // 每0.1秒检查一次

                try
                {
                    // 为所有在线玩家禁用体力消耗
                foreach (var player in Player.List)
                {
                    if (player != null && player.IsAlive)
                    {
                        // 禁用体力系统
                        // player.IsUsingStamina = false; // LabAPI没有这个属性
                    }
                }
                }
                catch (System.Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[无限体力] 系统错误: {ex.Message}");
                }
            }
        }

        // ==================== 观察者字幕系统 (从ExiledPlugin转移) ====================
        
        // 显示观察者欢迎字幕
        private void ShowWelcomeSubtitle(Player player)
        {
            try
            {
                if (player == null) return;

                if (player.Role == RoleTypeId.Spectator)
                {
                    // 第三行字幕
                    player.SendHint("若遇到BUG请及时加群报告", 2f);

                    // 第二行字幕
                    player.SendHint("你已死亡，马上将会复活，请稍作等待", 2f);

                    // 第一行字幕 - 等待0.5秒后显示，避免被覆盖
                    Timing.CallDelayed(0.5f, () =>
                    {
                        player.SendHint("欢迎来到<color=#00FFFF>咕咕嘎嘎服务器</color>|QQ群765339397", 2f);
                    });
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[观察者字幕] 显示失败: {ex.Message}");
            }
        }

        // ==================== 友利奈绪角色分配系统 (从ExiledPlugin转移) ====================
        
        // 友利奈绪角色分配
        private void AssignYuriNao(Player player)
        {
            if (player == null) return;

            try
            {
                // 设置为教程角色
                player.SetRole(RoleTypeId.Tutorial);

                // 使用主线程安全的延迟应用属性
                Timing.CallDelayed(0.1f, () =>
                {
                    try
                    {
                        // 设置血量
                        player.MaxHealth = 250f;
                        player.Health = 250f;

                        // 清空物品
                        player.ClearInventory();

                        // 给予硬币
                        player.AddItem(ItemType.Coin);

                        // 给予突击步枪
                        player.AddItem(ItemType.GunAK);

                        // 给予九尾狐特工钥匙卡
                        player.AddItem(ItemType.KeycardMTFOperative);

                    // 给予弹药
                    player.AddAmmo(ItemType.Ammo762x39, 250);

                    // 设置称号
                    player.GroupName = "友利奈绪";
                    player.GroupColor = "pink";

                    // 传送到GATEB
                        TeleportToGateB(player);

                        // 0.5秒后显示开局介绍
                        Timing.CallDelayed(0.5f, () =>
                        {
                            ShowYuriNaoIntroduction(player);
                        });

                        // 添加到友利奈绪列表
                        if (!yuriNaoPlayerIds.Contains(player.PlayerId))
                        {
                            yuriNaoPlayerIds.Add(player.PlayerId);
                        }

                        // 初始化位置追踪
                        yuriNaoLastPositions[player.PlayerId] = player.Position;
                        
                        LabApi.Features.Console.Logger.Info($"[友利奈绪] 成功分配友利奈绪角色给 {player.Nickname}");
                    }
                    catch (System.Exception ex)
                    {
                        LabApi.Features.Console.Logger.Error($"[友利奈绪] 角色分配延迟处理失败: {ex.Message}");
                    }
                });
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[友利奈绪] 角色分配失败: {ex.Message}");
            }
        }

        // 传送到GATEB
        private void TeleportToGateB(Player player)
        {
            try
            {
                if (player == null || !player.IsAlive) return;

                // 尝试获取GATEB房间
                var gateBRooms = Room.Get(RoomName.EzGateB);
                if (gateBRooms != null && gateBRooms.Count() > 0)
                {
                    var gateBRoom = gateBRooms.FirstOrDefault();
                    var spawnPosition = gateBRoom.Position;
                    // 向上偏移2米，防止卡地
                    spawnPosition.y += 2f;
                    player.Position = spawnPosition;

                    LabApi.Features.Console.Logger.Info($"[友利奈绪] {player.Nickname} 已传送到GATEB");
                }
                else
                {
                    LabApi.Features.Console.Logger.Warn("[友利奈绪] 找不到GATEB房间");
                }
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[友利奈绪] 传送到GATEB失败: {ex.Message}");
            }
        }

        // 清理友利奈绪玩家数据
        private void CleanupYuriNaoPlayer(Player player)
        {
            try
            {
                if (player == null) return;

                // 从友利奈绪列表中移除
                if (yuriNaoPlayerIds.Contains(player.PlayerId))
                {
                    yuriNaoPlayerIds.Remove(player.PlayerId);
                }

                // 清除冷却时间
                if (yuriNaoCooldowns.ContainsKey(player.PlayerId))
                {
                    yuriNaoCooldowns.Remove(player.PlayerId);
                }

                // 清除位置追踪
                if (yuriNaoLastPositions.ContainsKey(player.PlayerId))
                {
                    yuriNaoLastPositions.Remove(player.PlayerId);
                }

                // 重置称号
                player.GroupName = null;
                player.GroupColor = null;

                LabApi.Features.Console.Logger.Info($"[友利奈绪] 已清理玩家 {player.Nickname} 的友利奈绪数据");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[友利奈绪] 清理玩家数据失败: {ex.Message}");
            }
        }

        // ==================== 友利奈绪技能系统 (从ExiledPlugin转移) ====================
        


        private void ActivateYuriNaoAbility(Player player)
        {
            try
            {
                // 给予隐身效果（10秒）
                if (player.TryGetEffect("Invisible", out var invisibleEffect))
                {
                    player.EnableEffect(invisibleEffect, 1, 10f, true);
                }

                // 给予SCP-207效果（10秒，强度为4）
                if (player.TryGetEffect("Scp207", out var scp207Effect))
                {
                    player.EnableEffect(scp207Effect, 4, 10f, true);
                }

                // 显示技能激活提示
                player.SendHint("<color=#FF0000>友利奈绪技能激活！</color>\n<b>隐身+SCP-207*4效果持续10秒</b>", 3f);

                LabApi.Features.Console.Logger.Info($"[友利奈绪] {player.Nickname} 激活了技能");
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[友利奈绪] 激活技能失败: {ex.Message}");
            }
        }

        // 友利奈绪回血系统
        private void StartYuriNaoHealSystem()
        {
            Timing.RunCoroutine(YuriNaoHealCoroutine(), "YuriNaoHealCoroutine");
        }

        private IEnumerator<float> YuriNaoHealCoroutine()
        {
            while (true)
            {
                yield return Timing.WaitForSeconds(1f); // 每1秒检查一次

                try
                {
                foreach (var player in Player.List)
                {
                    if (player != null && player.IsAlive && IsYuriNao(player))
                    {

                    }
                }
                }
                catch (System.Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[友利奈绪] 回血协程错误: {ex.Message}");
                }
            }
        }

        // 友利奈绪硬币抛出处理
        private void HandleYuriNaoCoinFlip(Player player)
        {
            try
            {
                if (player == null || !player.IsAlive) return;

                // 检查冷却时间
                if (yuriNaoCooldowns.ContainsKey(player.PlayerId))
                {
                    float cooldownEndTime = yuriNaoCooldowns[player.PlayerId];
                    float currentTime = Time.time;

                    if (currentTime < cooldownEndTime)
                    {
                        float remainingTime = cooldownEndTime - currentTime;
                        player.SendHint($"<color=#FF0000>技能冷却中</color>，剩余时间: {Mathf.CeilToInt(remainingTime)}秒", 2f);
                        return;
                    }
                }

                // 触发友利奈绪技能
                ActivateYuriNaoAbility(player);

                // 设置冷却时间（40秒）
                yuriNaoCooldowns[player.PlayerId] = Time.time + 40f;
            }
            catch (System.Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[友利奈绪] 硬币处理失败: {ex.Message}");
            }
        }

    }
}








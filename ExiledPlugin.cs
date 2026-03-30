using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Collections;
using Exiled.API.Enums;
using Exiled.API.Features;
using Exiled.Events.EventArgs.Player;
using Exiled.Events.EventArgs.Server;
using Exiled.Events.Handlers;
using Exiled.Loader.Features;
using MEC;
using UnityEngine;
using Exiled.API.Interfaces;
using PlayerRoles;

namespace ClassLibrary6
{
    public class ExiledPlugin : Plugin<ExiledPlugin.Config>
    {
        public override string Author => "Your Name";
        public override string Name => "Observer Subtitle Plugin";
        public override string Prefix => "ObserverSubtitle";
        public override PluginPriority Priority => PluginPriority.Medium;

        private HashSet<uint> observerRespawnInfo = new HashSet<uint>();
        private float currentRespawnTime = Time.time + 10f;
        private PlayerRoles.Team currentRespawnTeam = PlayerRoles.Team.OtherAlive;
        
        // 友利奈绪系统（已完全转移到WelcomePlugin）
        // 不再需要任何友利奈绪相关代码

        public ExiledPlugin()
        {
            Instance = this;
        }

        public static ExiledPlugin Instance { get; private set; }

        public class Config : IConfig
        {
            public bool IsEnabled { get; set; } = true;
            public bool Debug { get; set; } = false;
        }

        public override void OnEnabled()
        {
            Exiled.Events.Handlers.Player.Joined += OnPlayerJoined;
            Exiled.Events.Handlers.Player.ChangingRole += OnPlayerChangedRole;
            Exiled.Events.Handlers.Player.Hurting += OnPlayerHurting;
            Exiled.Events.Handlers.Player.Handcuffing += OnPlayerHandcuffing; // 阻止SCP-999和SCP-CN-X被捆绑
            Exiled.Events.Handlers.Player.ChangingDangerState += OnPlayerChangingDangerState; // CNX和友利奈绪看到SCP不会激怒

            // SCP-914事件处理器 - 阻止SCP-CNX使用914
            Exiled.Events.Handlers.Scp914.Activating += OnScp914Activating;
            Exiled.Events.Handlers.Scp914.UpgradingPickup += OnScp914UpgradingPickup;
            Exiled.Events.Handlers.Scp914.UpgradingInventoryItem += OnScp914UpgradingInventoryItem;
            Exiled.Events.Handlers.Scp914.UpgradingPlayer += OnScp914UpgradingPlayer;

            // 启动无限体力系统
            StartInfiniteStaminaCoroutine();

            SubscribeEvents();
            base.OnEnabled();
        }

        public override void OnDisabled()
        {
            Exiled.Events.Handlers.Player.Joined -= OnPlayerJoined;
            Exiled.Events.Handlers.Player.ChangingRole -= OnPlayerChangedRole;
            Exiled.Events.Handlers.Player.Hurting -= OnPlayerHurting;
            Exiled.Events.Handlers.Player.Handcuffing -= OnPlayerHandcuffing;
            Exiled.Events.Handlers.Player.ChangingDangerState -= OnPlayerChangingDangerState;

            // SCP-914事件处理器 - 取消订阅
            Exiled.Events.Handlers.Scp914.Activating -= OnScp914Activating;
            Exiled.Events.Handlers.Scp914.UpgradingPickup -= OnScp914UpgradingPickup;
            Exiled.Events.Handlers.Scp914.UpgradingInventoryItem -= OnScp914UpgradingInventoryItem;
            Exiled.Events.Handlers.Scp914.UpgradingPlayer -= OnScp914UpgradingPlayer;

            // 停止无限体力系统协程
            Timing.KillCoroutines("InfiniteStaminaCoroutine");

            UnsubscribeEvents();
            base.OnDisabled();
        }

        private void OnPlayerJoined(JoinedEventArgs ev)
        {
            // 观察者字幕系统已转移到WelcomePlugin，这里不再处理
        }

        private void OnPlayerChangedRole(ChangingRoleEventArgs ev)
        {
            // 友利奈绪系统已完全转移到WelcomePlugin，这里不再处理
        }

        private void OnPlayerHurting(HurtingEventArgs ev)
        {
            // SCP-207物品效果伤害处理 - EXILED框架最直接方式
            if (ev.DamageHandler.Type == DamageType.Scp207)
            {
                ev.IsAllowed = false; // 阻止SCP-207伤害
            }
        }

        // 阻止SCP-999和SCP-CN-X被捆绑
        private void OnPlayerHandcuffing(Exiled.Events.EventArgs.Player.HandcuffingEventArgs ev)
        {
            try
            {
                if (ev.Target == null) return;

                // 通过血量上限跨框架检测角色
                // SCP-999: MaxHealth = 9999
                // SCP-CN-X: MaxHealth = 200

                // 检查是否是SCP-999（血量上限9999）
                if (ev.Target.MaxHealth == 9999f)
                {
                    ev.IsAllowed = false; // 阻止捆绑
                    if (ev.Player != null)
                    {
                        ev.Player.ShowHint("<color=#FFA500>你舍得绑一个为人民服务的人吗</color>", 3f);
                    }
                    return;
                }

                // 检查是否是SCP-CN-X（血量上限200）
                if (ev.Target.MaxHealth == 200f && ev.Target.Role == RoleTypeId.Tutorial)
                {
                    ev.IsAllowed = false; // 阻止捆绑
                    if (ev.Player != null)
                    {
                        ev.Player.ShowHint("<color=#FF0000>对方实力过于强悍，无法捆绑！</color>", 3f);
                    }
                    return;
                }
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }

        // CNX和友利奈绪看到SCP不会激怒
        private void OnPlayerChangingDangerState(Exiled.Events.EventArgs.Player.ChangingDangerStateEventArgs ev)
        {
            try
            {
                if (ev.Player == null || !ev.IsActivating) return;

                // 检查是否是SCP激怒（ScpEncounter）
                if (ev.Type == Exiled.API.Enums.DangerType.ScpEncounter)
                {
                    // 检查是否是CNX（血量上限200）
                    if (ev.Player.MaxHealth == 200f && ev.Player.Role == RoleTypeId.Tutorial)
                    {
                        ev.IsAllowed = false; // 阻止CNX被SCP激怒
                        return;
                    }

                    // 检查是否是友利奈绪（血量上限250）
                    if (ev.Player.MaxHealth == 250f && ev.Player.Role == RoleTypeId.Tutorial)
                    {
                        ev.IsAllowed = false; // 阻止友利奈绪被SCP激怒
                        return;
                    }
                }
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }

        private void SubscribeEvents()
        {
            Exiled.Events.Handlers.Server.RoundStarted += OnRoundStarted;
            Exiled.Events.Handlers.Server.RoundEnded += OnRoundEnded;
        }

        private void UnsubscribeEvents()
        {
            Exiled.Events.Handlers.Server.RoundStarted -= OnRoundStarted;
            Exiled.Events.Handlers.Server.RoundEnded -= OnRoundEnded;
        }

        private void OnRoundStarted()
        {
            // 友利奈绪分配已转移到WelcomePlugin，这里不再处理
        }

        private void OnRoundEnded(RoundEndedEventArgs ev)
        {
            // 友利奈绪系统已完全转移到WelcomePlugin，这里不再处理
        }

        private void StartInfiniteStaminaCoroutine()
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
                    foreach (var player in Exiled.API.Features.Player.List)
                    {
                        if (player != null && player.IsConnected && player.IsAlive)
                        {
                            // 禁用体力系统
                            player.IsUsingStamina = false;
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    // Error ignored
                }
            }
        }

        // ==================== SCP-914事件处理器 ====================
        private void OnScp914Activating(Exiled.Events.EventArgs.Scp914.ActivatingEventArgs ev)
        {
            try
            {
                if (ev.Player != null && IsCnx(ev.Player))
                {
                    ev.IsAllowed = false;

                }
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }

        private void OnScp914UpgradingPickup(Exiled.Events.EventArgs.Scp914.UpgradingPickupEventArgs ev)
        {
            try
            {
                // 检查是否有SCP-CNX在914区域附近
                foreach (var player in Exiled.API.Features.Player.List)
                {
                    if (player != null && player.IsConnected && player.IsAlive && IsCnx(player))
                    {
                        // 检查玩家是否在914区域附近
                        if (IsPlayerNearScp914(player))
                        {
                            ev.IsAllowed = false;
                            player.ShowHint("SCP-CNX无法使用SCP-914合成物品", 3f);
                            return;
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }

        private void OnScp914UpgradingInventoryItem(Exiled.Events.EventArgs.Scp914.UpgradingInventoryItemEventArgs ev)
        {
            try
            {
                if (ev.Player != null && IsCnx(ev.Player))
                {
                    ev.IsAllowed = false;
                    ev.Player.ShowHint("SCP-CNX无法使用SCP-914升级物品", 3f);
                }
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }

        private void OnScp914UpgradingPlayer(Exiled.Events.EventArgs.Scp914.UpgradingPlayerEventArgs ev)
        {
            try
            {
                if (ev.Player != null && IsCnx(ev.Player))
                {
                    ev.IsAllowed = false;
                    ev.Player.ShowHint("SCP-CNX无法使用SCP-914升级", 3f);
                }
            }
            catch (System.Exception ex)
            {
                // 静默处理异常
            }
        }

        private bool IsCnx(Exiled.API.Features.Player player)
        {
            if (player == null) return false;

            try
            {
                // 检查血量上限是否为200且角色为Tutorial
                if (player.IsAlive && player.MaxHealth == 200f && player.Role == RoleTypeId.Tutorial)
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

        private bool IsPlayerNearScp914(Exiled.API.Features.Player player)
        {
            try
            {
                if (player == null || !player.IsAlive) return false;

                // 获取914位置（这里使用一个大概的位置，您可以根据实际情况调整）
                var scp914Room = Exiled.API.Features.Room.Get(Exiled.API.Enums.RoomType.Lcz914);
                if (scp914Room != null)
                {
                    var distance = UnityEngine.Vector3.Distance(player.Position, scp914Room.Position);
                    return distance <= 20f; // 20米范围内
                }

                return false;
            }
            catch (System.Exception ex)
            {
                return false;
            }
        }
    }
}
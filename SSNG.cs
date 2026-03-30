using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.Handlers;
using LabApi.Loader.Features.Plugins;
using LabApi.Features.Wrappers;
using PlayerRoles;
using System.Collections.Generic;
using System.Linq;
using System;
using MEC;
using UnityEngine;
using Interactables.Interobjects.DoorUtils;
using MapGeneration;
using CustomPlayerEffects;

namespace ClassLibrary6
{
    public class SSNGPlugin : Plugin
    {
        public override string Name => "谁是内鬼模式插件";
        public override string Author => "YourName";
        public override string Description => "谁是内鬼游戏模式";
        public override Version Version => new Version(1, 0, 0);
        public override Version RequiredApiVersion => new Version(1, 1, 3);

        public static SSNGPlugin Instance { get; private set; }

        // ==================== 数据字段 ====================
        
        // 模式控制
        private bool isSSNGModeEnabled = false;
        public bool IsSSNGModeActive => isSSNGModeEnabled; // 公共属性供其他插件访问
        private const string MODE_PASSWORD = "133704";
        
        // 角色管理
        private HashSet<int> traitorPlayerIds = new HashSet<int>(); // 内鬼玩家ID
        private HashSet<int> civilianPlayerIds = new HashSet<int>(); // 平民玩家ID
        
        // 冷却时间管理
        private Dictionary<int, float> traitorCoinCooldowns = new Dictionary<int, float>(); // 内鬼硬币冷却
        private Dictionary<int, float> traitorWeaponCooldowns = new Dictionary<int, float>(); // 内鬼武器冷却
        
        // 投票系统
        private Dictionary<int, int> playerVotes = new Dictionary<int, int>(); // 玩家ID -> 投票给谁的ID
        private HashSet<int> playersWhoInitiatedVote = new HashSet<int>(); // 已经发起过投票的玩家ID（每局只能发起一次）
        private bool isVotingSession = false; // 是否在投票会议中
        private bool isVotingStarted = false; // 是否开始投票
        private CoroutineHandle votingTimeoutCoroutine; // 投票超时协程
        
        // 发电机追踪
        private HashSet<int> generatorActivatorIds = new HashSet<int>(); // 激活过发电机的玩家ID
        
        // 协程追踪
        private CoroutineHandle elevatorCoroutine;
        private CoroutineHandle powerOutageCoroutine;

        public override void Enable()
        {
            Instance = this;
            
            // 订阅事件
            ServerEvents.CommandExecuting += OnCommandExecuting;
            ServerEvents.RoundStarted += OnRoundStarted;
            ServerEvents.RoundEnded += OnRoundEnded;
            PlayerEvents.DroppingItem += OnPlayerDroppingItem;
            PlayerEvents.Dying += OnPlayerDying;
            PlayerEvents.ActivatedGenerator += OnActivatedGenerator;
            PlayerEvents.ChangedRole += OnPlayerChangedRole;
            
            LabApi.Features.Console.Logger.Info("[谁是内鬼] 插件已启用");
        }

        public override void Disable()
        {
            // 取消订阅事件
            ServerEvents.CommandExecuting -= OnCommandExecuting;
            ServerEvents.RoundStarted -= OnRoundStarted;
            ServerEvents.RoundEnded -= OnRoundEnded;
            PlayerEvents.DroppingItem -= OnPlayerDroppingItem;
            PlayerEvents.Dying -= OnPlayerDying;
            PlayerEvents.ActivatedGenerator -= OnActivatedGenerator;
            PlayerEvents.ChangedRole -= OnPlayerChangedRole;
            
            // 清理协程
            if (elevatorCoroutine.IsRunning)
                Timing.KillCoroutines(elevatorCoroutine);
            if (powerOutageCoroutine.IsRunning)
                Timing.KillCoroutines(powerOutageCoroutine);
            
            Instance = null;
            LabApi.Features.Console.Logger.Info("[谁是内鬼] 插件已禁用");
        }

        // ==================== 指令处理 ====================
        
        private void OnCommandExecuting(CommandExecutingEventArgs ev)
        {
            try
            {
                // 处理RA管理员指令
                if (ev.CommandType == LabApi.Features.Enums.CommandType.RemoteAdmin)
                {
                    var name = ev.CommandName ?? string.Empty;
                    var args = ev.Arguments.ToArray();

                    if (name.Equals("ssngmode", StringComparison.OrdinalIgnoreCase))
                    {
                        ev.IsAllowed = false;
                        HandleSSNGModeCommand(ev.Sender, args);
                        return;
                    }
                    
                    if (name.Equals("ssngtraitor", StringComparison.OrdinalIgnoreCase))
                    {
                        ev.IsAllowed = false;
                        HandleSetTraitorCommand(ev.Sender, args);
                        return;
                    }
                    
                    if (name.Equals("ssngcivilian", StringComparison.OrdinalIgnoreCase))
                    {
                        ev.IsAllowed = false;
                        HandleSetCivilianCommand(ev.Sender, args);
                        return;
                    }
                }

                // 处理玩家控制台指令
                if (ev.CommandType == LabApi.Features.Enums.CommandType.Client)
                {
                    var command = ev.CommandName ?? string.Empty;
                    var commandArgs = ev.Arguments.ToArray();

                    if (command.Equals("voteng", StringComparison.OrdinalIgnoreCase))
                    {
                        ev.IsAllowed = false;
                        HandleVoteNGCommand(ev.Sender, commandArgs);
                        return;
                    }

                    if (command.Equals("votepm", StringComparison.OrdinalIgnoreCase))
                    {
                        ev.IsAllowed = false;
                        HandleVotePMCommand(ev.Sender, commandArgs);
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 指令处理失败: {ex.Message}");
            }
        }

        // 处理ssngmode指令
        private void HandleSSNGModeCommand(CommandSender sender, string[] args)
        {
            if (args.Length < 1)
            {
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 用法: ssngmode passwd:133704 - 开启模式");
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 用法: ssngmode off - 关闭模式");
                return;
            }

            var input = args[0];
            
            // 开启模式
            if (input.Equals($"passwd:{MODE_PASSWORD}", StringComparison.OrdinalIgnoreCase))
            {
                if (isSSNGModeEnabled)
                {
                    LabApi.Features.Console.Logger.Info("[谁是内鬼] 谁是内鬼模式已经开启！");
                    return;
                }
                
                isSSNGModeEnabled = true;
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 谁是内鬼模式已开启！下一局将启动该模式");
                
                // 广播给所有玩家
                foreach (var player in Player.List)
                {
                    player?.SendBroadcast("谁是内鬼模式已开启！下一局生效", 10);
                }
            }
            // 关闭模式
            else if (input.Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                if (!isSSNGModeEnabled)
                {
                    LabApi.Features.Console.Logger.Info("[谁是内鬼] 谁是内鬼模式未开启！");
                    return;
                }
                
                isSSNGModeEnabled = false;
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 谁是内鬼模式已关闭！");
                
                // 广播给所有玩家
                foreach (var player in Player.List)
                {
                    player?.SendBroadcast("谁是内鬼模式已关闭", 5);
                }
            }
            else
            {
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 密码错误！");
            }
        }

        // 处理设置内鬼指令
        private void HandleSetTraitorCommand(CommandSender sender, string[] args)
        {
            if (!isSSNGModeEnabled)
            {
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 请先开启谁是内鬼模式！");
                return;
            }

            if (args.Length < 2 || !args[0].Equals("set", StringComparison.OrdinalIgnoreCase))
            {
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 用法: ssngtraitor set [玩家编号]");
                return;
            }

            if (!int.TryParse(args[1], out int playerId))
            {
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 无效的玩家编号");
                return;
            }

            var target = Player.Get(playerId);
            if (target == null)
            {
                LabApi.Features.Console.Logger.Info($"[谁是内鬼] 找不到ID为 {playerId} 的玩家");
                return;
            }

            AssignTraitor(target);
            LabApi.Features.Console.Logger.Info($"[谁是内鬼] 已将 {target.Nickname} 设置为内鬼");
        }

        // 处理设置平民指令
        private void HandleSetCivilianCommand(CommandSender sender, string[] args)
        {
            if (!isSSNGModeEnabled)
            {
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 请先开启谁是内鬼模式！");
                return;
            }

            if (args.Length < 2 || !args[0].Equals("set", StringComparison.OrdinalIgnoreCase))
            {
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 用法: ssngcivilian set [玩家编号]");
                return;
            }

            if (!int.TryParse(args[1], out int playerId))
            {
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 无效的玩家编号");
                return;
            }

            var target = Player.Get(playerId);
            if (target == null)
            {
                LabApi.Features.Console.Logger.Info($"[谁是内鬼] 找不到ID为 {playerId} 的玩家");
                return;
            }

            AssignCivilian(target);
            LabApi.Features.Console.Logger.Info($"[谁是内鬼] 已将 {target.Nickname} 设置为平民");
        }

        // 处理.voteng指令
        private void HandleVoteNGCommand(CommandSender sender, string[] args)
        {
            if (!isSSNGModeEnabled)
            {
                var player = Player.Get(sender.SenderId);
                player?.SendConsoleMessage("当前不在谁是内鬼模式中", "red");
                return;
            }

            if (args.Length < 1)
            {
                var player = Player.Get(sender.SenderId);
                player?.SendConsoleMessage("用法: .voteng tp - 开启投票会议", "white");
                return;
            }

            if (args[0].Equals("tp", StringComparison.OrdinalIgnoreCase))
            {
                var player = Player.Get(sender.SenderId);
                
                if (player == null) return;
                
                if (isVotingSession)
                {
                    player.SendConsoleMessage("投票会议已在进行中", "red");
                    return;
                }

                // 检查玩家是否已经发起过投票
                if (playersWhoInitiatedVote.Contains(player.PlayerId))
                {
                    player.SendConsoleMessage("你本局已经发起过投票，每局只能发起一次投票会议", "red");
                    return;
                }

                // 记录玩家已发起投票
                playersWhoInitiatedVote.Add(player.PlayerId);
                
                StartVotingSession();
                
                player.SendConsoleMessage("投票会议已发起", "green");
            }
        }

        // 处理.votepm指令
        private void HandleVotePMCommand(CommandSender sender, string[] args)
        {
            if (!isSSNGModeEnabled || !isVotingStarted)
            {
                var player = Player.Get(sender.SenderId);
                player?.SendConsoleMessage("当前不在投票阶段", "red");
                return;
            }

            var voter = Player.Get(sender.SenderId);
            if (voter == null) return;

            // 检查投票者是否为观察者或OVERWATCH
            if (voter.Role == RoleTypeId.Spectator || voter.Role == RoleTypeId.Overwatch)
            {
                voter.SendConsoleMessage("观察者和OVERWATCH不可参与投票", "red");
                return;
            }

            if (args.Length < 1)
            {
                // 显示所有玩家列表
                ShowPlayerList(voter);
                return;
            }

            if (!int.TryParse(args[0], out int targetId))
            {
                voter.SendConsoleMessage("无效的玩家编号", "red");
                return;
            }

            var target = Player.Get(targetId);
            if (target == null)
            {
                voter.SendConsoleMessage($"找不到ID为 {targetId} 的玩家", "red");
                return;
            }

            // 记录投票
            playerVotes[voter.PlayerId] = targetId;
            
            voter.SendConsoleMessage($"你已投票给 {target.Nickname} (ID: {targetId})", "green");
            
            // 检查是否所有人都投票完成
            CheckVotingComplete();
        }

        // ==================== 回合事件 ====================
        
        private void OnRoundStarted()
        {
            if (!isSSNGModeEnabled)
                return;

            try
            {
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 谁是内鬼模式启动中...");
                
                // TODO: 锁定回合（LabAPI可能不支持此功能）
                // LabApi.Features.Wrappers.Server.IsRoundLocked = true;
                
                // TODO: 开启友伤（LabAPI可能不支持此功能，需要通过配置文件）
                // LabApi.Features.Wrappers.Server.IsFriendlyFireEnabled = true;
                
                // 延迟2秒后执行初始化
                Timing.CallDelayed(2f, () =>
                {
                    // 删除地图上所有物品
                    ClearMapItems();
                    
                    // 分配角色
                    AssignSSNGRoles();
                    
                    // 启动电梯控制协程
                    elevatorCoroutine = Timing.RunCoroutine(ElevatorControlCoroutine());
                });
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 回合开始失败: {ex.Message}");
            }
        }

        private void OnRoundEnded(RoundEndedEventArgs ev)
        {
            if (!isSSNGModeEnabled)
                return;

            try
            {
                // 清理数据
                CleanupSSNGData();
                
                // 关闭模式（可选，如果希望每局都需要重新开启）
                // isSSNGModeEnabled = false;
                
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 回合结束，数据已清理");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 回合结束处理失败: {ex.Message}");
            }
        }

        // ==================== 角色分配 ====================
        
        private void AssignSSNGRoles()
        {
            try
            {
                var allPlayers = Player.List.Where(p => p != null && p.IsAlive).ToList();
                if (allPlayers.Count < 3)
                {
                    LabApi.Features.Console.Logger.Warn("[谁是内鬼] 玩家数量不足，至少需要3名玩家");
                    
                    // 广播给所有玩家
                    foreach (var player in Player.List)
                    {
                        player?.SendBroadcast("<color=#FF0000>玩家数量不足！至少需要3名玩家</color>", 10);
                    }
                    
                    // TODO: 解除回合锁定
                    // LabApi.Features.Wrappers.Server.IsRoundLocked = false;
                    return;
                }

                // 计算内鬼数量（玩家数/5，至少1个）
                // 先生成[总人数-1]名平民
                var random = new System.Random();
                var shuffledPlayers = allPlayers.OrderBy(x => random.Next()).ToList();
                
                // 先分配平民（总人数-1）
                for (int i = 0; i < allPlayers.Count - 1; i++)
                {
                    AssignCivilian(shuffledPlayers[i]);
                }
                
                // 最后一名玩家设为内鬼
                if (allPlayers.Count > 0)
                {
                    AssignTraitor(shuffledPlayers[allPlayers.Count - 1]);
                }

                LabApi.Features.Console.Logger.Info($"[谁是内鬼] 角色分配完成: 1名内鬼, {allPlayers.Count - 1}名平民");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 角色分配失败: {ex.Message}");
            }
        }

        private void AssignTraitor(Player player)
        {
            try
            {
                // 设置为D级人员
                player.SetRole(RoleTypeId.ClassD);

                Timing.CallDelayed(0.1f, () =>
                {
                    // 设置血量
                    player.MaxHealth = 1f;
                    player.Health = 1f;

                    // 清空物品
                    player.ClearInventory();

                    // 给予物品
                    player.AddItem(ItemType.GunCOM18);
                    player.AddItem(ItemType.Coin);
                    player.AddItem(ItemType.KeycardO5);
                    player.AddItem(ItemType.Flashlight);
                    
                // 给予1发子弹
                player.SetAmmo(ItemType.Ammo9x19, 1);

                // 设置称号（添加玩家编号）
                player.DisplayName = $"[谁是内鬼][玩家编号:{player.PlayerId}]{player.Nickname}";

                // 添加到内鬼列表
                traitorPlayerIds.Add(player.PlayerId);

                    // 计算内鬼总数和队友列表
                    int totalTraitors = traitorPlayerIds.Count;
                    string teammatesInfo = "";
                    
                    if (totalTraitors > 1)
                    {
                        var teammates = Player.List.Where(p => 
                            p != null && 
                            traitorPlayerIds.Contains(p.PlayerId) && 
                            p.PlayerId != player.PlayerId
                        ).ToList();
                        
                        if (teammates.Count > 0)
                        {
                            var teammateNames = string.Join(", ", teammates.Select(t => t.Nickname));
                            teammatesInfo = $"\n你的队友：<color=#FFFF00>{teammateNames}</color>";
                        }
                    }

                    // 显示开局提示
                    string hint = $"\n \n \n \n \n \n \n \n \n \n \n \n" +
                                  $"<size=25><color=#FF0000>本局，你是内鬼！</color>\n" +
                                  $"扔掉硬币即可关灯，你可以趁此机会杀人！\n" +
                                  $"<color=#FF0000>请不要当众拿出硬币和枪以防止被指控为内鬼</color>\n" +
                                  $"杀死所有人以取得胜利！\n" +
                                  $"你本局有 <color=#FFFF00>{totalTraitors - 1}</color> 名队友{teammatesInfo}\n" +
                                  $"<color=#00FF00>投票指令：.voteng tp</color></size>";
                    
                    player.SendHint(hint, 9999f);

                    LabApi.Features.Console.Logger.Info($"[谁是内鬼] {player.Nickname} 已被分配为内鬼");
                });
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 分配内鬼失败: {ex.Message}");
            }
        }

        private void AssignCivilian(Player player)
        {
            try
            {
                // 设置为D级人员
                player.SetRole(RoleTypeId.ClassD);

                Timing.CallDelayed(0.1f, () =>
                {
                    // 设置血量
                    player.MaxHealth = 1f;
                    player.Health = 1f;

                    // 清空物品
                    player.ClearInventory();

                // 给予物品
                player.AddItem(ItemType.KeycardO5);
                player.AddItem(ItemType.Flashlight);

                // 设置称号（添加玩家编号）
                player.DisplayName = $"[玩家编号:{player.PlayerId}]{player.Nickname}";

                // 添加到平民列表
                civilianPlayerIds.Add(player.PlayerId);

                    // 显示开局提示
                    string hint = $"\n \n \n \n \n \n \n \n \n \n \n \n \n \n " +
                                  $"<size=25><color=#00FF00>本局你是平民！</color>\n" +
                                  $"和其他队友一起打开所有电闸解锁或投票投出内鬼胜利\n" +
                                  $"<color=#FFFF00>投票指令：.voteng</color></size>";
                    
                    player.SendHint(hint, 9999f);

                    LabApi.Features.Console.Logger.Info($"[谁是内鬼] {player.Nickname} 已被分配为平民");
                });
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 分配平民失败: {ex.Message}");
            }
        }

        // ==================== 内鬼功能 ====================
        
        private void OnPlayerDroppingItem(PlayerDroppingItemEventArgs ev)
        {
            if (!isSSNGModeEnabled) return;
            if (!traitorPlayerIds.Contains(ev.Player.PlayerId)) return;
            if (ev.Item.Type != ItemType.Coin) return;

            try
            {
                // 检查冷却
                if (traitorCoinCooldowns.ContainsKey(ev.Player.PlayerId))
                {
                    float cooldownEndTime = traitorCoinCooldowns[ev.Player.PlayerId];
                    float currentTime = Time.time;

                    if (currentTime < cooldownEndTime)
                    {
                        float remainingTime = cooldownEndTime - currentTime;
                        ev.Player.SendHint($"<color=#FF0000>技能冷却中</color>，剩余时间: {Mathf.CeilToInt(remainingTime)}秒", 2f);
                        ev.IsAllowed = false; // 阻止丢弃
                        return;
                    }
                }

                // 阻止硬币掉落（防止正常丢弃）
                ev.IsAllowed = false;

                // 删除硬币
                ev.Player.RemoveItem(ev.Item);

                // 激活断电功能
                ActivatePowerOutage(ev.Player);

                // 设置冷却时间（120秒）
                traitorCoinCooldowns[ev.Player.PlayerId] = Time.time + 120f;

                LabApi.Features.Console.Logger.Info($"[谁是内鬼] 内鬼 {ev.Player.Nickname} 激活了断电");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 处理硬币掉落失败: {ex.Message}");
            }
        }

        private void ActivatePowerOutage(Player traitor)
        {
            try
            {
                // 广播给所有玩家
                foreach (var player in Player.List)
                {
                    player?.SendBroadcast("<color=#FF0000>内鬼关闭了电源</color>", 30);
                }

                // 给予内鬼SCP-1344效果（29秒）
                // TODO: LabAPI可能不支持直接给予效果，需要通过ReferenceHub访问
                if (traitor.ReferenceHub != null)
                {
                    traitor.ReferenceHub.playerEffectsController.EnableEffect<Scp1344>(29f, true);
                }

                // 启动断电协程
                powerOutageCoroutine = Timing.RunCoroutine(PowerOutageCoroutine());

                LabApi.Features.Console.Logger.Info("[谁是内鬼] 断电已激活");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 激活断电失败: {ex.Message}");
            }
        }

        private IEnumerator<float> PowerOutageCoroutine()
        {
            // 关闭全图灯光并锁定门
            foreach (var room in LabApi.Features.Wrappers.Room.List)
            {
                try
                {
                    // 关闭灯光30秒
                    if (room.LightController != null)
                    {
                        room.LightController.FlickerLights(30f);
                    }

                    // 锁定所有门
                    foreach (var door in room.Doors)
                    {
                        if (door != null)
                        {
                            door.IsOpened = false; // 关闭门
                            door.IsLocked = true; // 锁门
                        }
                    }
                }
                catch (Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[谁是内鬼] 处理房间断电失败: {ex.Message}");
                }
            }

            // 等待30秒
            yield return Timing.WaitForSeconds(30f);

            // 解锁门并恢复灯光
            foreach (var room in LabApi.Features.Wrappers.Room.List)
            {
                try
                {
                    // 恢复灯光
                    if (room.LightController != null)
                    {
                        room.LightController.LightsEnabled = true;
                    }
                    
                    // 解锁门
                    foreach (var door in room.Doors)
                    {
                        if (door != null)
                        {
                            door.IsLocked = false; // 解锁门
                        }
                    }
                }
                catch (Exception ex)
                {
                    LabApi.Features.Console.Logger.Error($"[谁是内鬼] 解锁门失败: {ex.Message}");
                }
            }

            LabApi.Features.Console.Logger.Info("[谁是内鬼] 断电结束");
        }

        private void OnPlayerDying(PlayerDyingEventArgs ev)
        {
            if (!isSSNGModeEnabled) return;
            if (ev.Attacker == null) return;
            if (!traitorPlayerIds.Contains(ev.Attacker.PlayerId)) return;

            try
            {
                // 内鬼杀人后删除武器
                var weapon = ev.Attacker.Items.FirstOrDefault(i => i.Type == ItemType.GunCOM18);
                if (weapon != null)
                {
                    ev.Attacker.RemoveItem(weapon);
                }

                // 30秒后刷新武器
                Timing.CallDelayed(30f, () =>
                {
                    if (ev.Attacker != null && ev.Attacker.IsAlive)
                    {
                        ev.Attacker.AddItem(ItemType.GunCOM18);
                        ev.Attacker.SetAmmo(ItemType.Ammo9x19, 1);
                        ev.Attacker.SendHint("<color=#00FF00>武器已刷新</color>", 3f);
                    }
                });

                LabApi.Features.Console.Logger.Info($"[谁是内鬼] 内鬼 {ev.Attacker.Nickname} 杀死了 {ev.Player.Nickname}");
                
                // 检查胜利条件
                CheckTraitorVictory();
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 处理内鬼杀人失败: {ex.Message}");
            }
        }

        // ==================== 发电机系统 ====================
        
        private void OnActivatedGenerator(PlayerActivatedGeneratorEventArgs ev)
        {
            if (!isSSNGModeEnabled) return;

            try
            {
                // 记录激活发电机的玩家
                if (!generatorActivatorIds.Contains(ev.Player.PlayerId))
                {
                    generatorActivatorIds.Add(ev.Player.PlayerId);
                }

                // 检查是否所有发电机都已激活
                int activatedCount = GetActivatedGeneratorCount();
                
                LabApi.Features.Console.Logger.Info($"[谁是内鬼] 发电机激活进度: {activatedCount}/3");

                if (activatedCount >= 3)
                {
                    HandleCivilianVictory();
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 处理发电机激活失败: {ex.Message}");
            }
        }

        private int GetActivatedGeneratorCount()
        {
            int count = 0;
            foreach (var generator in LabApi.Features.Wrappers.Generator.List)
            {
                if (generator != null && generator.Engaged)
                {
                    count++;
                }
            }
            return count;
        }

        // ==================== 投票系统 ====================
        
        private void StartVotingSession()
        {
            try
            {
                isVotingSession = true;
                isVotingStarted = false;
                playerVotes.Clear();

                // 传送所有玩家到LczGlassroom
                var glassroomRooms = LabApi.Features.Wrappers.Room.Get(RoomName.LczGlassroom);
                if (glassroomRooms != null && glassroomRooms.Count() > 0)
                {
                    var glassroomRoom = glassroomRooms.FirstOrDefault();
                    var spawnPosition = glassroomRoom.Position;
                    spawnPosition.y += 2f;

                    foreach (var player in Player.List.Where(p => p != null && p.IsAlive))
                    {
                        player.Position = spawnPosition;
                    }
                }
                else // Fallback if LczGlassroom is not found
                {
                    var toiletsRooms = LabApi.Features.Wrappers.Room.Get(RoomName.LczToilets);
                    if (toiletsRooms != null && toiletsRooms.Count() > 0)
                    {
                        var toiletsRoom = toiletsRooms.FirstOrDefault();
                        var spawnPosition = toiletsRoom.Position;
                        spawnPosition.y += 2f;

                        foreach (var player in Player.List.Where(p => p != null && p.IsAlive))
                        {
                            player.Position = spawnPosition;
                        }
                    }
                }

                // 关闭并锁定所有门
                LockAllDoors(true);

                // 会议期间所有玩家无敌
                foreach (var player in Player.List.Where(p => p != null && p.IsAlive))
                {
                    player.IsGodModeEnabled = true;
                }

                // 广播开启会议
                foreach (var player in Player.List)
                {
                    player?.SendBroadcast("<color=#FFFF00>开启会议</color>", 20);
                }

                // 20秒后开始投票
                Timing.CallDelayed(20f, () =>
                {
                    isVotingStarted = true;
                    
                    foreach (var player in Player.List)
                    {
                        player?.SendBroadcast("<color=#00FF00>控制台输入 .votepm 进行投票</color>", 10);
                        player?.SendConsoleMessage("控制台输入 .votepm [玩家编号] 进行投票", "yellow");
                        player?.SendConsoleMessage("输入 .votepm 查看玩家列表", "yellow");
                    }
                    
                    // 启动120秒投票超时计时器
                    votingTimeoutCoroutine = Timing.RunCoroutine(VotingTimeoutCoroutine());
                });

                LabApi.Features.Console.Logger.Info("[谁是内鬼] 投票会议已开启");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 开启投票会议失败: {ex.Message}");
            }
        }

        private void ShowPlayerList(Player player)
        {
            try
            {
                player.SendConsoleMessage("===== 玩家列表 =====", "white");
                player.SendConsoleMessage("使用方法: .votepm [玩家编号]", "yellow");
                player.SendConsoleMessage("", "white");

                foreach (var p in Player.List.Where(p => p != null && p.IsAlive && 
                    p.Role != RoleTypeId.Spectator && p.Role != RoleTypeId.Overwatch))
                {
                    string roleInfo = traitorPlayerIds.Contains(p.PlayerId) ? "[内鬼]" : "[平民]";
                    player.SendConsoleMessage($"ID: {p.PlayerId} | 名称: {p.Nickname} {roleInfo}", "white");
                }

                player.SendConsoleMessage("====================", "white");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 显示玩家列表失败: {ex.Message}");
            }
        }

        private void CheckVotingComplete()
        {
            try
            {
                // 排除观察者和OVERWATCH，只计算可参与投票的玩家
                var eligiblePlayers = Player.List.Where(p => p != null && p.IsAlive && 
                    p.Role != RoleTypeId.Spectator && p.Role != RoleTypeId.Overwatch).ToList();
                
                // 检查是否所有可参与投票的玩家都投票完成
                if (playerVotes.Count >= eligiblePlayers.Count)
                {
                    // 停止超时计时器
                    if (votingTimeoutCoroutine.IsRunning)
                        Timing.KillCoroutines(votingTimeoutCoroutine);
                    
                    ProcessVotingResult();
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 检查投票完成失败: {ex.Message}");
            }
        }
        
        private IEnumerator<float> VotingTimeoutCoroutine()
        {
            // 120秒倒计时，每秒显示剩余时间
            for (int remainingSeconds = 120; remainingSeconds > 0; remainingSeconds--)
            {
                // 每秒都显示倒计时和投票指令
                foreach (var player in Player.List.Where(p => p != null && p.IsAlive))
                {
                    player?.SendBroadcast($"<color=#FFFF00>投票剩余时间: {remainingSeconds}秒</color>\n<color=#00FF00>输入 .votepm [玩家编号] 进行投票</color>", 1);
                }
                
                yield return Timing.WaitForSeconds(1f);
            }
            
            try
            {
                if (isVotingStarted && isVotingSession)
                {
                    // 广播超时消息
                    foreach (var player in Player.List)
                    {
                        player?.SendBroadcast("<color=#FF0000>投票超时！自动结算投票结果</color>", 5);
                    }
                    
                    // 处理投票结果（即使没有全部投票）
                    ProcessVotingResult();
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 投票超时处理失败: {ex.Message}");
            }
        }

        private void ProcessVotingResult()
        {
            try
            {
                // 检查是否有人投票
                if (playerVotes.Count == 0)
                {
                    // 没有人投票
                    foreach (var player in Player.List)
                    {
                        player?.SendBroadcast("<color=#FFFF00>没有人投票，会议结束</color>", 5);
                    }
                    
                    // 解锁门继续游戏
                    LockAllDoors(false);
                    
                    // 会议结束，取消所有玩家无敌
                    foreach (var player in Player.List.Where(p => p != null && p.IsAlive))
                    {
                        player.IsGodModeEnabled = false;
                    }
                    
                    // 重置投票状态
                    isVotingSession = false;
                    isVotingStarted = false;
                    playerVotes.Clear();
                    // 注意：playersWhoInitiatedVote 不清理，因为每局只能发起一次投票
                    return;
                }
                
                // 统计票数
                Dictionary<int, int> voteCounts = new Dictionary<int, int>();
                foreach (var vote in playerVotes.Values)
                {
                    if (!voteCounts.ContainsKey(vote))
                        voteCounts[vote] = 0;
                    voteCounts[vote]++;
                }

                // 找出票数最高的玩家
                int maxVotes = voteCounts.Values.Max();
                var topVoted = voteCounts.Where(kvp => kvp.Value == maxVotes).Select(kvp => kvp.Key).ToList();

                // 如果有多人票数相同，随机选择一个
                var random = new System.Random();
                int votedOutPlayerId = topVoted[random.Next(topVoted.Count)];
                var votedOutPlayer = Player.Get(votedOutPlayerId);

                if (votedOutPlayer != null)
                {
                    bool isTraitor = traitorPlayerIds.Contains(votedOutPlayerId);

                    // 广播投票结果
                    string resultMessage = $"<color=#FF0000>{votedOutPlayer.Nickname}</color> 被投出！" +
                                         (isTraitor ? "\n<color=#00FF00>Ta是内鬼！</color>" : "\n<color=#FFFF00>Ta不是内鬼...</color>");
                    
                    foreach (var player in Player.List)
                    {
                        player?.SendBroadcast(resultMessage, 10);
                    }

                    // 处死被投出的玩家
                    votedOutPlayer.Kill("被投票投出");
                    
                    // 设置为OVERWATCH观察者模式
                    Timing.CallDelayed(0.1f, () =>
                    {
                        if (votedOutPlayer != null && !votedOutPlayer.IsAlive)
                        {
                            votedOutPlayer.SetRole(RoleTypeId.Overwatch);
                        }
                    });

                    // 如果是内鬼，给予所有平民经验
                    if (isTraitor)
                    {
                        GiveExperienceToCivilians(200, "投出内鬼");
                    }
                    
                    // 无论是否投出内鬼，都解锁所有门
                    LockAllDoors(false);
                    
                    // 会议结束，取消所有玩家无敌
                    foreach (var player in Player.List.Where(p => p != null && p.IsAlive))
                    {
                        player.IsGodModeEnabled = false;
                    }
                }

                // 重置投票状态
                isVotingSession = false;
                isVotingStarted = false;
                playerVotes.Clear();
                // 注意：playersWhoInitiatedVote 不清理，因为每局只能发起一次投票

                LabApi.Features.Console.Logger.Info($"[谁是内鬼] 投票结束，{votedOutPlayer?.Nickname} 被投出");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 处理投票结果失败: {ex.Message}");
            }
        }

        // ==================== 胜利条件 ====================
        
        private void HandleCivilianVictory()
        {
            try
            {
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 平民胜利！");

                // 处死所有内鬼
                foreach (var traitorId in traitorPlayerIds.ToList())
                {
                    var traitor = Player.Get(traitorId);
                    if (traitor != null && traitor.IsAlive)
                    {
                        traitor.Kill("发电机全部激活，平民胜利");
                        
                        // 设置为OVERWATCH观察者模式
                        Timing.CallDelayed(0.1f, () =>
                        {
                            if (traitor != null && !traitor.IsAlive)
                            {
                                traitor.SetRole(RoleTypeId.Overwatch);
                            }
                        });
                    }
                }

                // 锁定所有大门
                LockAllDoors(true);

                // 给予平民经验
                GiveExperienceToCivilians(200, "平民胜利");
                
                // 给予激活发电机的玩家额外经验
                foreach (var activatorId in generatorActivatorIds)
                {
                    var activator = Player.Get(activatorId);
                    if (activator != null)
                    {
                        GiveExperienceToPlayer(activator, 500, "激活发电机");
                    }
                }

                // 广播胜利消息
                foreach (var player in Player.List)
                {
                    player?.SendBroadcast("<color=#00FF00>平民胜利！发电机全部激活！</color>", 15);
                }

                // TODO: 取消回合锁定，准备结束
                // LabApi.Features.Wrappers.Server.IsRoundLocked = false;
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 处理平民胜利失败: {ex.Message}");
            }
        }

        private void CheckTraitorVictory()
        {
            try
            {
                // 检查是否所有平民都已死亡
                bool allCiviliansDead = true;
                foreach (var civilianId in civilianPlayerIds)
                {
                    var civilian = Player.Get(civilianId);
                    if (civilian != null && civilian.IsAlive)
                    {
                        allCiviliansDead = false;
                        break;
                    }
                }

                if (allCiviliansDead && civilianPlayerIds.Count > 0)
                {
                    HandleTraitorVictory();
                    return;
                }

                // 检查是否只剩下平民（所有内鬼都死了）
                bool allTraitorsDead = true;
                foreach (var traitorId in traitorPlayerIds)
                {
                    var traitor = Player.Get(traitorId);
                    if (traitor != null && traitor.IsAlive)
                    {
                        allTraitorsDead = false;
                        break;
                    }
                }

                if (allTraitorsDead && traitorPlayerIds.Count > 0)
                {
                    HandleCivilianOnlyVictory();
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 检查内鬼胜利失败: {ex.Message}");
            }
        }

        private void HandleTraitorVictory()
        {
            try
            {
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 内鬼胜利！");

                // 广播胜利消息
                foreach (var player in Player.List)
                {
                    player?.SendBroadcast("<color=#FF0000>内鬼胜利！所有平民被消灭！</color>", 15);
                }

                // TODO: 取消回合锁定，准备结束
                // LabApi.Features.Wrappers.Server.IsRoundLocked = false;
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 处理内鬼胜利失败: {ex.Message}");
            }
        }

        private void HandleCivilianOnlyVictory()
        {
            try
            {
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 平民胜利！所有内鬼被消灭！");

                // 广播胜利消息
                foreach (var player in Player.List)
                {
                    player?.SendBroadcast("<color=#00FF00>平民胜利！所有内鬼被消灭！</color>", 15);
                }

                // 给予所有平民经验
                GiveExperienceToCivilians(200, "消灭所有内鬼");

                // TODO: 取消回合锁定，准备结束
                // LabApi.Features.Wrappers.Server.IsRoundLocked = false;
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 处理平民独存胜利失败: {ex.Message}");
            }
        }

        // ==================== 辅助功能 ====================
        
        private void ClearMapItems()
        {
            try
            {
                int count = 0;
                foreach (var pickup in LabApi.Features.Wrappers.Pickup.List.ToList())
                {
                    if (pickup != null)
                    {
                        pickup.Destroy();
                        count++;
                    }
                }
                LabApi.Features.Console.Logger.Info($"[谁是内鬼] 已清理 {count} 个地图物品");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 清理地图物品失败: {ex.Message}");
            }
        }

        private void LockAllDoors(bool shouldLock)
        {
            try
            {
                foreach (var door in LabApi.Features.Wrappers.Door.List)
                {
                    if (door != null)
                    {
                        if (shouldLock)
                        {
                            door.IsOpened = false; // 关闭门
                            door.IsLocked = true; // 锁门
                        }
                        else
                        {
                            door.IsLocked = false; // 解锁门
                        }
                    }
                }
                LabApi.Features.Console.Logger.Info($"[谁是内鬼] 所有门已{(shouldLock ? "锁定" : "解锁")}");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 门控制失败: {ex.Message}");
            }
        }

        private IEnumerator<float> ElevatorControlCoroutine()
        {
            while (isSSNGModeEnabled)
            {
                // TODO: 控制电梯上下移动
                // 由于LabAPI可能没有直接控制电梯的API，这部分暂时不实现
                // 如果需要实现，可以查找Elevator相关的API
                
                yield return Timing.WaitForSeconds(30f);
            }
        }

        private void GiveExperienceToCivilians(int amount, string reason)
        {
            try
            {
                foreach (var civilianId in civilianPlayerIds)
                {
                    var civilian = Player.Get(civilianId);
                    if (civilian != null)
                    {
                        GiveExperienceToPlayer(civilian, amount, reason);
                    }
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 给予平民经验失败: {ex.Message}");
            }
        }

        private void GiveExperienceToPlayer(Player player, int amount, string reason)
        {
            try
            {
                // 调用WelcomePlugin的经验系统
                if (WelcomePlugin.Instance != null)
                {
                    var method = WelcomePlugin.Instance.GetType().GetMethod("AddExperience", 
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    
                    if (method != null)
                    {
                        method.Invoke(WelcomePlugin.Instance, new object[] { player, amount, reason });
                        LabApi.Features.Console.Logger.Info($"[谁是内鬼] 给予 {player.Nickname} {amount} 经验 ({reason})");
                    }
                    else
                    {
                        LabApi.Features.Console.Logger.Warn("[谁是内鬼] 找不到AddExperience方法");
                    }
                }
                else
                {
                    LabApi.Features.Console.Logger.Warn("[谁是内鬼] WelcomePlugin实例为空，无法给予经验");
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 给予玩家经验失败: {ex.Message}");
            }
        }

        private void CleanupSSNGData()
        {
            try
            {
                traitorPlayerIds.Clear();
                civilianPlayerIds.Clear();
                traitorCoinCooldowns.Clear();
                traitorWeaponCooldowns.Clear();
                playerVotes.Clear();
                playersWhoInitiatedVote.Clear(); // 回合结束时清理，新回合可以重新发起投票
                generatorActivatorIds.Clear();
                isVotingSession = false;
                isVotingStarted = false;
                
                // 停止所有协程
                if (elevatorCoroutine.IsRunning)
                    Timing.KillCoroutines(elevatorCoroutine);
                if (powerOutageCoroutine.IsRunning)
                    Timing.KillCoroutines(powerOutageCoroutine);
                if (votingTimeoutCoroutine.IsRunning)
                    Timing.KillCoroutines(votingTimeoutCoroutine);
                
                // TODO: 恢复友伤设置（LabAPI可能不支持）
                // LabApi.Features.Wrappers.Server.IsFriendlyFireEnabled = false;
                
                LabApi.Features.Console.Logger.Info("[谁是内鬼] 数据已清理");
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 清理数据失败: {ex.Message}");
            }
        }

        // ==================== 角色变更事件处理 ====================
        
        /// <summary>
        /// 角色变更事件处理器 - 在谁是内鬼模式下阻止任何插件角色生成
        /// </summary>
        private void OnPlayerChangedRole(LabApi.Events.Arguments.PlayerEvents.PlayerChangedRoleEventArgs ev)
        {
            try
            {
                // 只有在谁是内鬼模式下才阻止插件角色生成
                if (!isSSNGModeEnabled)
                    return;

                if (ev?.Player == null)
                    return;

                var player = ev.Player;
                var newRole = player.Role;

                // 检查是否是插件角色（通过血量上限判断）
                // 插件角色通常有特殊的血量上限
                bool isPluginRole = IsPluginRole(player, newRole);

                if (isPluginRole)
                {
                    // 阻止插件角色生成，强制设置为ClassD
                    Timing.CallDelayed(0.1f, () =>
                    {
                        try
                        {
                            if (player != null && player.IsAlive)
                            {
                                // 如果玩家已经是内鬼或平民，保持原角色
                                if (traitorPlayerIds.Contains(player.PlayerId) || civilianPlayerIds.Contains(player.PlayerId))
                                {
                                    return;
                                }

                                // 否则设置为ClassD（平民）
                                player.SetRole(RoleTypeId.ClassD);
                                
                                LabApi.Features.Console.Logger.Info($"[谁是内鬼] 阻止了玩家 {player.Nickname} 的插件角色生成");
                            }
                        }
                        catch (Exception ex)
                        {
                            LabApi.Features.Console.Logger.Error($"[谁是内鬼] 阻止插件角色失败: {ex.Message}");
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 角色变更事件处理失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 检查是否是插件角色
        /// </summary>
        private bool IsPluginRole(Player player, RoleTypeId role)
        {
            try
            {
                // 检查是否是标准游戏角色
                var standardRoles = new[]
                {
                    RoleTypeId.ClassD,
                    RoleTypeId.Scientist,
                    RoleTypeId.FacilityGuard,
                    RoleTypeId.NtfCaptain,
                    RoleTypeId.NtfSergeant,
                    RoleTypeId.NtfSpecialist,
                    RoleTypeId.NtfPrivate,
                    RoleTypeId.ChaosConscript,
                    RoleTypeId.ChaosRifleman,
                    RoleTypeId.ChaosRepressor,
                    RoleTypeId.ChaosMarauder,
                    RoleTypeId.Scp173,
                    RoleTypeId.Scp096,
                    RoleTypeId.Scp049,
                    RoleTypeId.Scp079,
                    RoleTypeId.Scp106,
                    RoleTypeId.Scp939,
                    RoleTypeId.Scp3114,
                    RoleTypeId.Spectator,
                    RoleTypeId.Overwatch,
                    RoleTypeId.Tutorial
                };

                // 如果是标准角色，不是插件角色
                if (standardRoles.Contains(role))
                    return false;

                // 检查血量上限是否异常（插件角色通常有特殊血量）
                if (player.MaxHealth != 100f && player.MaxHealth != 200f && player.MaxHealth != 250f)
                {
                    return true;
                }

                // 检查是否是Tutorial角色但有特殊血量（通常是插件角色）
                if (role == RoleTypeId.Tutorial || player.MaxHealth != 100f)
                {
                    return true;
                }

                return false;
            }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Error($"[谁是内鬼] 检查插件角色失败: {ex.Message}");
                return false;
            }
        }
    }
}

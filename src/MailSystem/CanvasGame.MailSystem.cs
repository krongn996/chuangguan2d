#if CLIENT
namespace GameEntry;

using static CanvasGame;
using static SaveSystem;
using static PlayerSystem;
using static SkillSystem;

/// <summary>邮件与兑换码逻辑：兑换码生成邮件，邮件附件领取后入账。</summary>
internal static class MailSystem
{
    /// <summary>未领取邮件数量，用于设置按钮角标。</summary>
    internal static int UnclaimedCount()
    {
        var count = 0;
        foreach (var mail in mails)
        {
            if (!mail.Claimed)
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>
    /// 兑换码兑换：成功时生成一封带附件的邮件并记录已使用；返回给玩家看的提示文案。
    /// </summary>
    internal static string Redeem(string? rawCode, out bool isError)
    {
        var code = (rawCode ?? "").Trim();
        if (code.Length == 0)
        {
            isError = true;
            return "请输入兑换码";
        }

        RedeemCodeDef? def = null;
        foreach (var item in RedeemCodes)
        {
            if (string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase))
            {
                def = item;
                break;
            }
        }

        if (def == null)
        {
            isError = true;
            return "兑换码无效";
        }

        if (redeemedCodes.Contains(def.Code))
        {
            isError = true;
            return "该兑换码已使用过";
        }

        redeemedCodes.Add(def.Code);

        var mail = new Mail
        {
            Id = "m" + Environment.TickCount64,
            Title = def.Title,
            Body = def.Body,
            TimeText = DateTimeOffset.Now.ToString("MM-dd HH:mm"),
            Diamonds = def.Diamonds,
            Crystals = def.Crystals,
        };
        if (def.ShardWeaponId > 0 && def.ShardCount > 0)
        {
            mail.Shards.Add(new MailShardReward { WeaponId = def.ShardWeaponId, Count = def.ShardCount });
        }

        // 最新邮件排在最前。
        mails.Insert(0, mail);
        TrySave();

        isError = false;
        return "兑换成功，奖励已发送到邮件";
    }

    /// <summary>领取单封邮件，返回是否领取成功（已领取/空邮件返回 false）。</summary>
    internal static bool Claim(Mail? mail)
    {
        if (mail == null || mail.Claimed)
        {
            return false;
        }

        Grant(mail);
        mail.Claimed = true;
        TrySave();
        return true;
    }

    /// <summary>一键领取，返回本次领取的邮件数。</summary>
    internal static int ClaimAll()
    {
        var claimed = 0;
        foreach (var mail in mails)
        {
            if (mail.Claimed)
            {
                continue;
            }

            Grant(mail);
            mail.Claimed = true;
            claimed++;
        }

        if (claimed > 0)
        {
            TrySave();
        }
        return claimed;
    }

    private static void Grant(Mail mail)
    {
        diamondCount += mail.Diamonds;
        crystalCount += mail.Crystals;
        foreach (var shard in mail.Shards)
        {
            if (shard.Count <= 0)
            {
                continue;
            }

            weaponShardCounts[shard.WeaponId] =
                (weaponShardCounts.TryGetValue(shard.WeaponId, out var current) ? current : 0) + shard.Count;
        }

        RecalculatePlayerStats();
    }

    /// <summary>邮件附件文案，例如「钻石×10000  突破水晶×100  森源长弓碎片×10000」。</summary>
    internal static string RewardText(Mail mail)
    {
        var parts = new List<string>();
        if (mail.Diamonds > 0)
        {
            parts.Add("钻石×" + mail.Diamonds);
        }
        if (mail.Crystals > 0)
        {
            parts.Add("突破水晶×" + mail.Crystals);
        }
        foreach (var shard in mail.Shards)
        {
            if (shard.Count <= 0)
            {
                continue;
            }

            var weapon = WeaponById(shard.WeaponId);
            parts.Add((weapon != null ? weapon.Name : "武器") + "碎片×" + shard.Count);
        }

        return parts.Count == 0 ? "无附件" : string.Join("  ", parts);
    }
}
#endif

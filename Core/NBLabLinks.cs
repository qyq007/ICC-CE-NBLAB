using System;

namespace ICCNBLab.Core
{
    /// <summary>NOBOOK 各学科、各学段的网页入口。</summary>
    public static class NBLabLinks
    {
        public const string StageJunior = "Junior";
        public const string StageSenior = "Senior";

        public const string SubjectChemistry = "Chemistry";
        public const string SubjectPhysics = "Physics";
        public const string SubjectBiology = "Biology";

        public static readonly string[] Stages = { StageJunior, StageSenior };
        public static readonly string[] Subjects = { SubjectChemistry, SubjectPhysics, SubjectBiology };

        public static string StageLabel(string stage)
        {
            switch (stage)
            {
                case StageJunior: return "初中";
                case StageSenior: return "高中";
                default: return "未选择";
            }
        }

        public static string StageSubtitle(string stage)
        {
            switch (stage)
            {
                case StageJunior: return "七 · 八 · 九年级";
                case StageSenior: return "高一 · 高二 · 高三";
                default: return string.Empty;
            }
        }

        public static string SubjectLabel(string subject)
        {
            switch (subject)
            {
                case SubjectPhysics: return "物理";
                case SubjectBiology: return "生物";
                default: return "化学";
            }
        }

        /// <summary>
        /// 由学段与学科拼出 NB 实验室资源库首页。学段为空时返回 null。
        /// 入口规则与 NOBOOK 官网「体验初中版 / 体验高中版」一致。
        /// </summary>
        public static string HomeUrl(string subject, string stage)
        {
            if (stage != StageJunior && stage != StageSenior)
                return null;

            int gradeId = stage == StageJunior ? 2 : 3;

            switch (subject)
            {
                case SubjectPhysics:
                    return "https://wl.nobook.com/#/console/templates/resource?grade_id=" + gradeId;
                case SubjectBiology:
                    return (stage == StageJunior
                        ? "https://czsw.nobook.com"
                        : "https://gzsw.nobook.com") + "/#/console/templates/resource";
                default:
                    return "https://hx.nobook.com/#/console/templates/resource?grade_id=" + gradeId;
            }
        }

        public static string CurrentHomeUrl()
        {
            return HomeUrl(ConfigStore.Current.Subject, ConfigStore.Current.Stage);
        }
    }
}

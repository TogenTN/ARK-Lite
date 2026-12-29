namespace ArkLite;

internal static class RateHelp
{
    // Map by setting name. Several player and dinosaur fields share a caption.
    internal static string For(RateItem item)=>item.Key switch{
        "XPMultiplier"=>L.S("Сколько опыта получаешь за те же действия. При ×2 опыта вдвое больше."),
        "TamingSpeedMultiplier"=>L.S("Чем выше значение, тем быстрее приручаются существа."),
        "HarvestAmountMultiplier"=>L.S("Чем выше значение, тем больше ресурсов приносит сбор."),
        "EggHatchSpeedMultiplier"=>L.S("Чем выше значение, тем быстрее вылупляются детёныши."),
        "BabyMatureSpeedMultiplier"=>L.S("Чем выше значение, тем быстрее растут детёныши."),
        "MatingIntervalMultiplier"=>L.S("Уменьши значение, чтобы сократить перерыв между спариваниями."),
        "BabyCuddleIntervalMultiplier"=>L.S("Чем меньше значение, тем чаще детёныш просит заботы."),
        "BabyFoodConsumptionSpeedMultiplier"=>L.S("Чем выше значение, тем быстрее заканчивается еда у детёнышей."),
        "BabyImprintAmountMultiplier"=>L.S("Увеличь значение, чтобы за один уход получить больше привязанности."),
        "BabyImprintingStatScaleMultiplier"=>L.S("Влияет на прибавку к характеристикам от привязанности."),
        "BabyCuddleGracePeriodMultiplier"=>L.S("Увеличь значение, чтобы осталось больше времени на просьбу детёныша."),
        "BabyCuddleLoseImprintQualitySpeedMultiplier"=>L.S("Чем меньше значение, тем медленнее теряется привязанность при пропуске ухода."),
        "PlayerDamageMultiplier" or "DinoDamageMultiplier"=>L.S("Увеличь значение, чтобы атаки наносили больше урона."),
        "PlayerResistanceMultiplier" or "DinoResistanceMultiplier"=>L.S("Уменьши значение, чтобы получать меньше урона от атак."),
        "PlayerCharacterFoodDrainMultiplier" or "DinoCharacterFoodDrainMultiplier"=>L.S("Чем меньше значение, тем реже нужно есть."),
        "PlayerCharacterWaterDrainMultiplier"=>L.S("Чем меньше значение, тем реже нужно пить."),
        "PlayerCharacterStaminaDrainMultiplier" or "DinoCharacterStaminaDrainMultiplier"=>L.S("Уменьши значение, чтобы выносливости хватало дольше."),
        "PlayerCharacterHealthRecoveryMultiplier" or "DinoCharacterHealthRecoveryMultiplier"=>L.S("Чем выше значение, тем быстрее восстанавливается здоровье."),
        "DinoCountMultiplier"=>L.S("Чем выше значение, тем больше диких существ может появиться на карте."),
        "DayCycleSpeedScale"=>L.S("Увеличь значение, чтобы сутки проходили быстрее."),
        "DayTimeSpeedScale"=>L.S("Увеличь значение, чтобы сократить светлую часть суток."),
        "NightTimeSpeedScale"=>L.S("Увеличь значение, чтобы ночь проходила быстрее."),
        "ResourcesRespawnPeriodMultiplier"=>L.S("Уменьши значение, чтобы ресурсы появлялись снова быстрее."),
        "DifficultyOffset"=>L.S("Влияет на уровни диких существ. Выбери значение от 0 до 1."),
        "OverrideOfficialDifficulty"=>L.S("Оставь 0, чтобы игра выбрала предел сложности для карты."),
        var key when key.StartsWith("PerLevelStatsMultiplier_Player[",StringComparison.Ordinal)=>L.S("Влияет на прибавку за одно очко, вложенное в эту характеристику персонажа."),
        var key when key.StartsWith("PerLevelStatsMultiplier_DinoTamed[",StringComparison.Ordinal)=>L.S("Влияет на прибавку за одно очко, вложенное в эту характеристику приручённого существа."),
        _=>L.S("Передвинь ползунок или введи число в поле справа.")
    };
}

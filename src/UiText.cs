using System.Text.RegularExpressions;

namespace SpireAdvisor;

// Only translate advisor terms. Game-provided card and character names stay untouched.
public sealed class UiText
{
    public static int Language(string locale) => locale.ToLowerInvariant().Split('-', '_')[0] switch
    {
        "zh" or "zhs" or "zht" or "chs" or "cht" => 0,
        "ja" or "jp" or "jpn" or "jap" => 2,
        "ko" or "kor" or "kr" => 3,
        "pt" or "por" or "ptb" or "ptbr" or "pob" or "bra" => 4,
        "fr" or "fra" or "fre" => 5,
        _ => 1
    };

    public int Index { get; }
    public UiText(string locale) => Index = Language(locale);
    public string this[string term] => Catalog.TryGetValue(term,out var row) ? row[Index] : term;
    public string Format(string text) => Index == 0 ? text : Tokens.Replace(text, m => this[m.Value]);

    // zh | en | ja | ko | pt | fr
    const string Rows = """
拿牌门槛|Pick threshold|獲得基準|획득 기준|Limiar de escolha|Seuil de sélection
不推荐拿牌|Skip this reward|今回はスキップ推奨|카드 획득 비추천|Melhor não pegar cartas|Mieux vaut passer
优先考虑|Pick|おすすめ|추천|Escolha|Choix conseillé
优先移除|Remove first|削除候補|우선 제거|Remova primeiro|À retirer en priorité
删牌|Remove|削除|제거|Remover|Retirer
当前流派|Deck archetype|現在のデッキ|현재 덱 유형|Estilo do baralho|Archétype du deck
尚未成型|Undecided|未確定|미정|Indefinido|Indéterminé
目标|Target|目標|목표|Meta|Objectif
自动|Auto|自動|자동|Auto|Auto
详情|Details|詳細|상세|Detalhes|Détails
隐藏|Hide|非表示|숨기기|Ocultar|Masquer
张|cards|枚|장|cartas|cartes
金|gold|ゴールド|골드|ouro|or
生命|HP|HP|체력|PV|PV
通用|General|汎用|범용|Geral|Polyvalent
力量流|Strength|筋力|힘|Força|Force
毒流|Poison|毒|독|Veneno|Poison
厄运流|Doom|破滅|파멸|Ruína|Fatalité
召唤流|Summon|召喚|소환|Invocação|Invocation
锻造流|Forge|鍛造|제련|Forja|Forge
星星流|Stars|星|별|Estrelas|Étoiles
集中流|Focus|集中|밀집|Foco|Concentration
消耗流|Exhaust|廃棄|소멸|Exaustão|Épuisement
自伤流|Self-damage|自傷|자해|Sacrifício|Sacrifice
防御流|Block|ブロック|방어도|Bloqueio|Blocage
易伤流|Vulnerable|弱体|취약|Vulnerável|Vulnérabilité
过牌流|Card draw|ドロー|드로우|Compra|Pioche
输出|Damage|火力|피해|Dano|Dégâts
防御|Defense|防御|방어|Defesa|Défense
过牌|Draw|ドロー|드로우|Compra|Pioche
能量|Energy|エナジー|에너지|Energia|Énergie
成长|Scaling|成長|성장|Progressão|Progression
效果待评估|Unrated effect|未評価|미평가|Efeito não avaliado|Effet non évalué
基准|Base |基準|기본 |Base |Base
已升级|Upgraded|強化済み|강화됨|Melhorada|Améliorée
同类重复|Duplicate|重複|중복|Repetição|Doublon
牌组偏厚|Large deck|デッキ過多|큰 덱|Baralho grande|Deck volumineux
补足|Needs: |不足補完：|보완: |Falta: |Besoin :
前期输出|Early damage|序盤火力|초반 피해|Dano inicial|Dégâts initiaux
已有流派|Archetype fit|相性|덱 적합도|Afinidade|Affinité
卡牌联动|Card synergy|カード連携|카드 시너지|Sinergia de cartas|Synergie de cartes
遗物联动|Relic synergy|レリック連携|유물 시너지|Sinergia de relíquias|Synergie de reliques
团队|Team|チーム|팀|Equipe|Équipe
综合|Balanced|バランス|균형|Equilibrada|Équilibré
保守|Safe|安全|안전|Segura|Prudent
高收益|High reward|高報酬|고보상|Alto retorno|Gain élevé
战斗|Fight|戦闘|전투|Combate|Combat
精英|Elite|エリート|엘리트|Elite|Élite
篝火|Rest|休憩|휴식|Descanso|Repos
宝箱|Chest|宝箱|보물|Baú|Coffre
首领|Boss|ボス|보스|Chefe|Boss
先古之民|Ancient|古代人|고대인|Ancião|Ancien
未知|Unknown|不明|미지|Incógnita|Inconnu
可消费商店|Affordable shops: |購入可：|구매 가능: |Lojas acessíveis: |Boutiques abordables :
商店|Shop|商店|상점|Loja|Boutique
购物|Purchases: |購入：|구매: |Compras: |Achats :
人次||回|회||
收益|Gain: |報酬|보상 |Ganho: |Gain :
风险|Risk: |危険度|위험 |Risco: |Risque :
，|, |、|, |, |,
""";
    static readonly Dictionary<string,string[]> Catalog = Rows.Split('\n')
        .Select(line=>line.TrimEnd('\r').Split('|')).ToDictionary(row=>row[0]);
    static readonly Regex Tokens = new(string.Join("|", Catalog.Keys.OrderByDescending(k=>k.Length).Select(Regex.Escape)));
}

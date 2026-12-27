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
建议集火|Focus fire|集中攻撃|집중 공격|Concentrar ataques|Cible prioritaire
设置|Settings|設定|설정|Configurações|Réglages
复盘|Run review|振り返り|기록 보기|Histórico|Bilan
地图提示|Map hints|マップ案内|지도 안내|Dicas do mapa|Conseils de carte
切换路线|Switch route|ルート切替|경로 전환|Alternar rota|Changer d’itinéraire
出牌提示|Combat hints|戦闘ヒント|전투 힌트|Dicas de combate|Conseils de combat
放弃|Abandoned|放棄|포기|Abandonadas|Abandons
拿牌提示|Card picks|カード選択|카드 선택|Escolha de cartas|Choix de cartes
事件与遗物|Events and relics|イベントとレリック|이벤트 및 유물|Eventos e relíquias|Événements et reliques
队友血量|Ally HP|味方のHP|아군 체력|PV dos aliados|PV des alliés
战斗策略|Combat style|戦闘方針|전투 전략|Estilo de combate|Style de combat
字号|Font size|文字サイズ|글자 크기|Tamanho da fonte|Taille du texte
透明度|Opacity|不透明度|불투명도|Opacidade|Opacité
垂直偏移|Vertical offset|縦位置|수직 위치|Deslocamento vertical|Décalage vertical
记录对局|Record runs|プレイを記録|기록 저장|Registrar partidas|Enregistrer les parties
清空复盘|Clear history|履歴を消去|기록 삭제|Limpar histórico|Effacer le bilan
恢复默认|Reset settings|初期設定|기본값 복원|Restaurar padrões|Réinitialiser
再次确认|Press F5 again|再度F5|F5 다시 누르기|F5 novamente|Encore F5
未完成|Unfinished|未完了|미완료|Incompletas|En cours
胜利|Victory|勝利|승리|Vitória|Victoire
失败|Defeat|敗北|패배|Derrota|Défaite
胜率|Win rate|勝率|승률|Taxa de vitória|Taux de victoire
未选|Not taken|未選択|미선택|Não escolhida|Non choisie
推荐记录|Suggested|推奨|추천|Sugestão|Suggestion
失血|Damage taken|被ダメージ|피해량|Dano sofrido|Dégâts subis
平均失血最高|Highest mean damage taken|平均被ダメージ最大|평균 피해 최대|Maior dano médio recebido|Dégâts moyens subis les plus élevés
组合斩杀预估|Estimated combo kill|連続撃破予測|연계 처치 예상|Abate em sequência previsto|Élimination en combo estimée
优先击倒|Finish target|撃破優先|처치 우선|Finalizar alvo|Achever la cible
队友支援|Support ally|味方支援|아군 지원|Apoiar aliado|Aider un allié
降低失血|Reduce HP loss|被害軽減|피해 감소|Reduzir dano|Limiter les dégâts
优先输出|Deal damage|攻撃優先|공격 우선|Atacar|Attaquer
考虑使用|Consider using|使用を検討|사용 고려|Considere usar|Envisager
成型度|Maturity|完成度|완성도|Maturidade|Maturité
条件增益|Conditional value|条件付き効果|조건부 효과|Efeito condicional|Effet conditionnel
多段力量|Strength per hit|多段と筋力|다단 공격과 힘|Força por golpe|Force par coup
差距|Gap|差|차이|Diferença|Écart
主要因素|Key factor|主な要因|주요 요인|Fator principal|Facteur clé
即时战力|Combat readiness|即戦力|전투력|Força imediata|Force immédiate
短板已补齐|Needs covered|弱点なし|약점 없음|Sem lacunas|Besoins couverts
短板|Needs|不足|부족|Faltas|Besoins
群攻|AoE|全体攻撃|광역|Área|Zone
临近精英|Elite ahead|エリート間近|엘리트 임박|Elite à frente|Élite proche
临近首领|Boss ahead|ボス間近|보스 임박|Chefe à frente|Boss proche
首领成长|Boss scaling|ボス戦の成長|보스 성장|Escala contra chefe|Progression face au boss
首领防御|Boss defense|ボス戦の防御|보스 방어|Defesa contra chefe|Défense face au boss
流派组件|Synergy|構築パーツ|덱 연계|Sinergia|Synergie
过渡饱和|Redundant|過剰|과잉|Redundante|Superflu
普通过渡|Filler|つなぎ|임시|Provisória|Transition
输出过渡|Early damage|火力補強|공격 보강|Dano imediato|Dégâts immédiats
防御过渡|Early defense|防御補強|방어 보강|Defesa imediata|Défense immédiate
群攻过渡|AoE coverage|全体攻撃補強|광역 보강|Dano em área|Dégâts de zone
未过门槛|Below pick threshold|基準未達|기준 미달|Abaixo do limiar|Seuil non dépassé
灵魂流|Souls|ソウル|영혼|Almas|Âmes
启动组件|Enabler|起動札|시동 카드|Ativador|Amorce
收益组件|Payoff|活用札|연계 카드|Sinergia|Synergie
辅助|Utility|補助|보조|Suporte|Soutien
缺少启动牌|Missing enabler|起動札不足|시동 카드 부족|Falta ativador|Amorce manquante
自伤风险|Self-damage risk|自傷リスク|자해 위험|Risco de autolesão|Risque de blessure
低血防御|Low HP defense|低HP時の守り|저체력 방어|Defesa com PV baixo|Défense à PV faibles
群体输出|Area damage|全体攻撃|광역 피해|Dano em área|Dégâts de zone
后期成长|Late scaling|終盤の成長|후반 성장|Escala tardia|Progression tardive
充能球冲突|Orb conflict|オーブ競合|구체 충돌|Conflito de orbes|Conflit d’orbes
星星不足|Low star supply|星不足|별 부족|Poucas estrelas|Manque d’étoiles
费用压力|Cost pressure|コスト負担|비용 부담|Custo elevado|Coût élevé
加快循环|Faster cycling|回転加速|순환 가속|Ciclo rápido|Cycle accéléré
遗物升级|Relic upgrade|レリック強化|유물 강화|Melhoria de relíquia|Amélioration de relique
毒流|Poison|毒|독|Veneno|Poison
小刀流|Shivs|ナイフ|단도|Adagas|Surins
弃牌流|Discard|捨て札|버리기|Descarte|Défausse
敏捷流|Dexterity|敏捷性|민첩|Destreza|Dextérité
技能流|Skills|スキル|스킬|Habilidades|Compétences
虚弱流|Weak|脱力|약화|Fraqueza|Faiblesse
打击流|Strikes|ストライク|타격|Golpes|Frappes
攻击连打流|Attack chain|連続攻撃|연속 공격|Ataques em série|Enchaînement
闪电流|Lightning|ライトニング|전기|Raio|Foudre
冰霜流|Frost|フロスト|냉기|Gelo|Givre
黑暗流|Dark|ダーク|암흑|Trevas|Ténèbres
玻璃流|Glass|ガラス|유리|Vidro|Verre
充能球流|Orbs|オーブ|구체|Orbes|Orbes
状态流|Status|状態異常|상태이상|Estado|Statuts
零费流|Zero cost|ゼロコスト|0비용|Custo zero|Coût nul
能力流|Powers|パワー|파워|Poderes|Pouvoirs
等离子流|Plasma|プラズマ|플라스마|Plasma|Plasma
灾厄流|Doom|破滅|파멸|Ruína|Fatalité
奥斯提流|Osty attacks|オスティ攻撃|오스티 공격|Ataques de Osty|Attaques d’Osty
虚无流|Ethereal|エセリアル|휘발성|Etéreo|Éthéré
高费流|High cost|高コスト|고비용|Custo alto|Coût élevé
减益流|Debuffs|弱体効果|디버프|Penalidades|Malus
无色流|Colorless|無色|무색|Incolor|Incolore
生成流|Creation|生成|생성|Criação|Création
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
跳过|Skip|スキップ|건너뛰기|Pular|Passer
减伤|Damage reduction|被ダメ軽減|피해 감소|Redução de dano|Réduction des dégâts
商店回血|Shop heal|商店回復|상점 회복|Cura na loja|Soin en boutique
事件回血|Event heal|イベント回復|이벤트 회복|Cura em eventos|Soin en événement
其他可选|Other options|その他の選択肢|기타 선택지|Outras opções|Autres options
商店失效|Breaks on shop spend|商店消費で無効|상점 소비 시 무효|Quebra ao gastar na loja|Perdu en boutique
张|cards|枚|장|cartas|cartes
金|gold|ゴールド|골드|ouro|or
生命|HP|HP|체력|PV|PV
通用|General|汎用|범용|Geral|Polyvalent
力量流|Strength|筋力|힘|Força|Force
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
数值效率|Card efficiency|コスト効率|카드 효율|Eficiência|Efficacité
主流派|Primary|主軸|주 전략|Principal|Principal
副流派|Secondary|副軸|보조 전략|Secundário|Secondaire
联动就绪|Synergy active|連携成立|연계 가능|Sinergia ativa|Synergie active
可补收益牌|Look for payoffs|活用札候補|연계 카드 보강|Buscar sinergia|Chercher une synergie
可补启动牌|Look for enablers|起動札候補|시동 카드 보강|Buscar ativador|Chercher une amorce
谨慎选择|Review risks|慎重に選択|신중히 선택|Avalie os riscos|Évaluer les risques
随机效果|Random outcome|ランダム効果|무작위 효과|Efeito aleatório|Effet aléatoire
致命风险|Lethal risk|致死リスク|사망 위험|Risco fatal|Risque mortel
稀有度估分|Rarity estimate|レア度評価|희귀도 추정|Estimativa por raridade|Estimation par rareté
已持有|Already owned|所持済み|이미 보유|Já possui|Déjà obtenu
最大生命|Max HP|最大HP|최대 체력|PV máximos|PV max
无法获金|No gold gain|ゴールド獲得不可|골드 획득 불가|Sem ganho de ouro|Aucun gain d’or
金币收益|Gold gain|ゴールド獲得|골드 획득|Ganho de ouro|Gain d’or
禁用药水|No new potions|ポーション入手不可|포션 획득 불가|Sem novas poções|Aucune nouvelle potion
敌方力量|Enemy Strength|敵の筋力|적 힘|Força inimiga|Force ennemie
费用随机|Random costs|ランダムコスト|무작위 비용|Custos aleatórios|Coûts aléatoires
诅咒|Curse|呪い|저주|Maldição|Malédiction
失去遗物|Lose relic|レリック喪失|유물 상실|Perder relíquia|Perdre une relique
失去药水|Lose potion|ポーション喪失|포션 상실|Perder poção|Perdre une potion
无药水空位|Potion slots full|ポーション枠なし|포션 슬롯 가득 참|Sem espaço para poções|Emplacements pleins
药水|Potion|ポーション|포션|Poção|Potion
升级|Upgrade|強化|강화|Melhorar|Améliorer
降级|Downgrade|弱化|강화 해제|Rebaixar|Dégrader
附魔|Enchant|エンチャント|부여|Encantar|Enchanter
受伤牌|Wound card|負傷カード|부상 카드|Carta de Ferida|Carte Blessure
战斗风险|Combat risk|戦闘リスク|전투 위험|Risco de combate|Risque de combat
离开|Leave|去る|떠나기|Sair|Partir
变化|Transform|変化|변화|Transformar|Transformer
出牌受限|Play limit|プレイ枚数制限|사용 제한|Limite de cartas|Limite de cartes
过牌受限|Draw limit|ドロー制限|드로우 제한|Compra limitada|Pioche limitée
首回合能量减少|Less energy on turn one|初ターンのエナジー減少|첫 턴 에너지 감소|Menos energia no primeiro turno|Moins d’énergie au premier tour
遗物|Relic|レリック|유물|Relíquia|Relique
遗物联动|Relic synergy|レリック連携|유물 시너지|Sinergia de relíquias|Synergie de reliques
团队|Team|チーム|팀|Equipe|Équipe
综合|Balanced|バランス|균형|Equilibrada|Équilibré
保守|Safe|安全|안전|Segura|Prudent
高收益|High reward|高報酬|고보상|Alto retorno|Gain élevé
暂无可靠出牌建议|No reliable play|推奨手なし|추천 수 없음|Sem jogada confiável|Aucun coup fiable
预计伤害|Est. damage|予想ダメージ|예상 피해|Dano estimado|Dégâts estimés
来袭|Incoming|被ダメージ予測|받을 피해|Ataque recebido|Attaque prévue
预计生命|Est. HP|予想HP|예상 체력|PV estimados|PV estimés
单牌斩杀|Single-card lethal|一枚で撃破|한 장으로 처치|Abate com uma carta|Élimination en une carte
结算后重算|Recheck after play|使用後再計算|사용 후 재계산|Recalcular após jogar|Recalcul après jeu
战斗|Fight|戦闘|전투|Combate|Combat
精英|Elite|エリート|엘리트|Elite|Élite
建议休息|Rest|休憩推奨|휴식 추천|Descansar|Se reposer
建议升级|Upgrade|強化推奨|강화 추천|Melhorar|Améliorer
暂无建议|No rest or upgrade suggested|休憩・強化の推奨なし|휴식·강화 추천 없음|Sem sugestão de descanso ou melhoria|Ni repos ni amélioration conseillés
休息后|Est. after rest|休憩後の予測|휴식 후 예상|Estimativa após descanso|Estimation après repos
留足生命|Health buffer|HPを確保|체력 확보|Reserva de vida|Marge de PV
生命偏低|Low HP|HP不足|낮은 체력|Pouca vida|PV faibles
无可用升级|No upgrade available|強化不可|강화 불가|Sem melhoria disponível|Amélioration indisponible
升级收益|Upgrade value|強化効果|강화 효과|Ganho da melhoria|Gain d’amélioration
查看升级预览|See upgrade preview|強化プレビュー参照|강화 미리보기 참조|Ver prévia da melhoria|Voir l’aperçu
耗能|Cost|コスト|비용|Custo|Coût
每段伤害|Damage per hit|一撃のダメージ|타격당 피해|Dano por golpe|Dégâts par coup
格挡值|Block|ブロック|방어도|Bloqueio|Blocage
卡牌张数|Cards|枚数|카드 수|Cartas|Cartes
次数|Repeats|回数|횟수|Repetições|Répétitions
力量|Strength|筋力|힘|Força|Force
敏捷|Dexterity|敏捷性|민첩|Destreza|Dextérité
易伤|Vulnerable|弱体|취약|Vulnerável|Vulnérable
虚弱|Weak|脱力|약화|Fraqueza|Faiblesse
中毒|Poison|毒|중독|Veneno|Poison
集中|Focus|集中力|밀집|Foco|Concentration
星星|Stars|スター|별|Estrelas|Étoiles
灾厄|Doom|破滅|파멸|Ruína|Désastre
召唤|Summon|召喚|소환|Invocar|Invocation
锻造|Forge|鍛造|제련|Forjar|Forge
额外伤害|Bonus damage|追加ダメージ|추가 피해|Dano extra|Dégâts bonus
效果数值|Effect|効果量|효과 수치|Efeito|Effet
篝火|Rest|休憩|휴식|Descanso|Repos
宝箱|Chest|宝箱|보물|Baú|Coffre
首领|Boss|ボス|보스|Chefe|Boss
先古之民|Ancient|古代人|고대인|Ancião|Ancien
未知|Unknown|不明|미지|Incógnita|Inconnu
可消费商店|Affordable shops: |購入可：|구매 가능: |Lojas acessíveis: |Boutiques abordables :
建议购买|Buy|購入候補|구매 추천|Comprar|Acheter
暂无可购项|No eligible items|購入候補なし|구매 가능 항목 없음|Sem opções disponíveis|Aucun achat possible
金币不足|Not enough gold|ゴールド不足|골드 부족|Ouro insuficiente|Or insuffisant
建议存钱|Save gold|温存推奨|골드 절약|Guardar ouro|Économiser
后续折扣|Future discounts|今後の割引|추후 할인|Descontos futuros|Réductions futures
持续收益|Long-term value|継続効果|지속 효과|Valor a longo prazo|Gain durable
药水储备|Potion reserve|ポーション確保|포션 비축|Reserva de poções|Réserve de potions
精简牌组|Thin deck|デッキ圧縮|덱 압축|Enxugar baralho|Alléger le deck
预算|Budget|予算|예산|Orçamento|Budget
合计|Total|合計|합계|Total|Total
余额|Left|残金|잔액|Saldo|Reste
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

const TOKEN = (function(){
  try {
    const q = new URLSearchParams(location.search).get('token');
    if (q) { try { sessionStorage.setItem('arena_diy_token', q); } catch(_){} return q; }
    const h = new URLSearchParams((location.hash || '').replace(/^#/, '')).get('token');
    if (h) { try { sessionStorage.setItem('arena_diy_token', h); } catch(_){} return h; }
    return sessionStorage.getItem('arena_diy_token') || '';
  } catch(_) { return ''; }
})();
const REALM_CN = { LianQi:'炼气', ZhuJi:'筑基', JinDan:'金丹', YuanYing:'元婴', HuaShen:'化神', FanXu:'返虚' };
const TYPE_CN = { Normal:'普通', Consume:'消耗', Sustain:'持续', Refine:'炼化', Change:'变化' };
const COLOR_SWATCHES = ['#9D1022','#C84B28','#B21D81','#2A8F4A','#1F7A8C','#2C81BF','#6A3AB2','#9A6212','#5E4B3C'];

const STEP_KINDS = [
  ['attack','⚔ 攻击'],['def','🛡 加防'],['anima','💧 灵气'],['buff','✨ 增减/加至Buff'],
  ['heal','❤ 恢复生命'],['direct_damage','🩸 失去生命/造伤'],['lose_hp_max_hp','🔥 减生命及上限'],['max_hp','♥ 生命上限'],
  ['tipo','💪 体魄'],['max_tipo','体魄上限'],['growth','🌱 本牌成长'],
  ['card_atk_mod','⚡ 本牌攻修正/转化'],['stat_alias','💧 属性视为Buff'],['cost_sub','🌿 耗灵改耗资源'],['add_trigger','⏱ 限时/限次触发'],
  ['damage_reduce','🛡 减伤次数盾'],['activate_next_wuxing','🌊 激活后格五行'],['activate_unattacked_wuxing','🥁 激活未攻五行'],
  ['jump_slot','⏩ 跳至指定/上下张'],['skip_turn','🧊 无法行动(停回合)'],['skip_next_card','跳过下N张牌'],
  ['action_again','⚡ 再次行动'],['action_again_cap','🐉 再动上限+N'],
  ['transfer_buff','🔄 转移Buff/负面'],['halve_debuffs','✂ 负面减半'],['cleanse_debuff','清除负面'],['remove_buff','移除指定Buff'],
  ['enchant_next','✨ 下张牌附魔'],['enchant_next_attack','🎯 下次攻击附带'],
  ['debuff_potency','⚖ 虚弱/破绽%'],['reverse_order','反转顺序'],['swap_cards','交换牌位'],
  ['add_xingwei','加星位'],['upgrade_deck_card','升级牌'],
  ['spend','💎 消耗分支'],['repeat','🔁 重复N次'],['if','❓ 条件IF']
];

const SCALE_SOURCES = [
  ['none','无动态缩放'],
  ['keyword_play_count','🔥 本场用过「关键词」牌次数'],
  ['unique_keyword_play_count','🔖 本场用过不同「关键词」种数'],
  ['deck_keyword_count','📚 卡组中含「关键词」牌数'],
  ['growth','🌱 本牌[成长]值'],
  ['play_count','本牌已打出次数'],
  ['self_buff','自身指定 Buff/负面'],
  ['enemy_buff','敌方指定 Buff/负面'],
  ['self_debuff_count','自身全部负面总层数'],
  ['enemy_debuff_count','敌方全部负面总层数'],
  ['self_debuff_types','自身负面种类数'],
  ['enemy_debuff_types','敌方负面种类数'],
  ['both_debuff_count','双方负面总层数'],
  ['self_tipo','自身体魄'],
  ['self_tipo_max','自身体魄上限'],
  ['enemy_tipo','敌方体魄'],
  ['tipo_diff','双方体魄差'],
  ['self_anima','自身灵气'],
  ['enemy_anima','敌方灵气'],
  ['self_def','自身防御'],
  ['enemy_def','敌方防御'],
  ['self_hp','自身生命'],
  ['enemy_hp','敌方生命'],
  ['self_max_hp','自身生命上限'],
  ['enemy_max_hp','敌方生命上限'],
  ['self_lost_hp','自身已损生命'],
  ['enemy_lost_hp','敌方已损生命'],
  ['max_hp_diff','双方生命上限差'],
  ['hp_diff','双方生命差'],
  ['wuxing_active_count','已激活五行数'],
  ['self_zongzi_count','自身粽子状态数'],
  ['enemy_zongzi_count','敌方粽子状态数'],
  ['slot_index','当前格号 (1..8)'],
  ['turn_number','当前回合数'],
  ['last_delta','上次消耗/转移/减半值']
];

const COND_KINDS = [
  ['lianyun','连云（上张牌激活连云）'],['xianji','先机（本场首次打出此牌）'],['xianshou','先手（我方先手）'],
  ['houzhao','后招（再次打出此牌）'],['xingwei','星位（当前格为星位）'],
  ['slot_odd','奇数格 (1/3/5/7)'],['slot_even','偶数格 (2/4/6/8)'],['slot_index_cmp','格号比较 (1..8)'],
  ['turn_cmp','回合数比较'],['neighbor_name','相邻牌含关键词'],['wounded','击伤（造成掉血）'],
  ['wuxing_active','已激活五行'],['self_buff_cmp','自身 Buff/负面 比较'],['enemy_buff_cmp','敌方 Buff/负面 比较'],
  ['self_stat_cmp','自身属性比较'],['enemy_stat_cmp','敌方属性比较'],['last_delta_cmp','上次变动值比较'],['gua_chance','概率%（卦象必成）'],
  ['formula_cmp','🧮 公式比较']
];

const TRIG_TIMINGS = [
  ['before_card','己方使用指定/任意牌时（出牌前）'],
  ['after_card','己方使用指定/任意牌后'],
  ['enemy_before_card','敌方使用指定/任意牌时'],
  ['enemy_after_card','敌方使用指定/任意牌后'],
  ['turn_start','每回合开始时'],
  ['turn_start_after_def','每回合开始时（防减半后）'],
  ['turn_end','每回合结束时'],
  ['on_hit','每次受伤（掉血）时'],
  ['on_wound','每次击伤敌方时'],
  ['before_attacked','⚔ 被攻击前（先手反击）'],
  ['on_def_loss','失去防御时（可设每失N防）'],
  ['on_gain','✨ 自身获得灵气/指定Buff时'],
  ['enemy_on_gain','🎯 敌方获得灵气/指定Buff时']
];

const FORMULA_CHIPS = [
  ['kuangjian','用过狂剑'],['played_cards','已用牌数'],['growth','成长值'],
  ['enemy_neishang','敌内伤'],['enemy_debuff','敌全负面'],['enemy_debuff_types','敌负面种'],
  ['self_debuff','己全负面'],['both_debuff','双负面'],['self_tipo','己体魄'],
  ['self_jiagong','加攻'],['self_yunhai','云海'],['self_shuishi','水势'],['self_shenfa','身法'],
  ['self_lianyun','连云数'],['add_hp_count','累计回血'],['turn_def_lost','回合失防'],['gained_shenfa','累计身法'],
  ['self_buff(645)','木刺'],['enemy_buff(590)','内伤多触发'],['slot','格号'],['turn','回合'],
  ['unique_lingjian','灵剑种数'],['last_card_attacked','上牌攻过'],['enemy_last_card_attacked','敌上牌攻过'],
  ['recent_unattacked_2','近2牌未攻'],['turn_attacks','本回攻击数'],['turn_plays','本回出牌数'],
  ['prev_turn_def_gained','上回加防'],['enchant_gap','附魔间隔']
];

const TEMPLATES = [
  { id:'kuangjian_end', cat:'atk', title:'⚔ 狂剑·终式（用过狂剑加攻追击）', desc:'基础3攻 + 每用过1次「狂剑」多1攻，并追加1次攻击（动态段数可自由调）。',
    build:p=>{ p.onPlay=[
      {kind:'attack',target:'enemy',count:2,amount:{base:3,scaleOp:'+',scaleSource:'keyword_play_count',scaleFilter:'狂剑',scaleNumerator:1,scaleDenominator:1}}
    ]; } },
  { id:'self_growth', cat:'atk', title:'🌱 自成长攻击牌（狂剑二式风格）', desc:'6攻 + 本牌成长值，每次使用后本牌成长 +3（越打越强）。',
    build:p=>{ p.onPlay=[
      {kind:'attack',target:'enemy',count:1,amount:{base:6,scaleOp:'+',scaleSource:'growth',scaleNumerator:1,scaleDenominator:1}},
      {kind:'growth',target:'self',amount:{base:3}}
    ]; } },
  { id:'cat_sustain', cat:'sus', title:'🐱 持续：使用「猫」牌加10身法', desc:'参考逍遥猫爪：生命上限+5并回血5，持续：使用「猫」牌时加10身法。',
    cardType:'Sustain',
    build:p=>{ p.onPlay=[{kind:'max_hp',target:'self',amount:{base:5}},{kind:'heal',target:'self',amount:{base:5}}];
      p.triggers=[{timing:'before_card',filterName:'猫',maxTriggers:0,passiveInDeck:false,steps:[{kind:'buff',target:'self',buffId:15,amount:{base:10}}]}]; } },
  { id:'neishang_x2', cat:'ctrl', title:'🔥 内伤生效重复两次', desc:'施加4层内伤 + 1层「内伤多触发(590)」，内伤每回合生效2次。',
    build:p=>{ p.onPlay=[
      {kind:'buff',target:'enemy',buffId:100,amount:{base:4}},
      {kind:'buff',target:'enemy',buffId:590,amount:{base:1}}
    ]; } },
  { id:'jump_slot', cat:'ctrl', title:'⏩ 用后跳至第 1 张牌', desc:'7攻后立即跳至第 1 张牌重新循环（可自由改 1~8 格、上一张、下张关键词牌）。',
    build:p=>{ p.onPlay=[
      {kind:'attack',target:'enemy',count:1,amount:{base:7}},
      {kind:'jump_slot',target:'self',jumpMode:'slot',amount:{base:1}}
    ]; } },
  { id:'muci', cat:'atk', title:'🌿 木刺吸血（原生645/646）', desc:'获得3层木刺 + 1层加攻转木刺，并发动6×2攻（攻击自动吸血）。',
    build:p=>{ p.onPlay=[
      {kind:'buff',target:'self',buffId:645,amount:{base:3}},
      {kind:'buff',target:'self',buffId:646,amount:{base:1}},
      {kind:'attack',target:'enemy',count:2,amount:{base:6}}
    ]; } },
  { id:'bengquan_lian', cat:'sus', title:'👊 崩拳附魔（顺延崩拳·连）', desc:'6攻，给下一张「崩拳」追加8攻+1破绽；遇「崩拳·连」自动顺延给第三张。',
    build:p=>{ p.onPlay=[
      {kind:'attack',target:'enemy',count:1,amount:{base:6}},
      {kind:'enchant_next',filterName:'崩拳',count:1,passThroughLianBeng:true,thenSteps:[
        {kind:'attack',target:'enemy',count:1,amount:{base:8}},
        {kind:'buff',target:'enemy',buffId:102,amount:{base:1}}
      ]}
    ]; } },
  { id:'next_atk', cat:'sus', title:'🎯 下一次攻击附带破防与内伤', desc:'下一次攻击伤害+6、无视防御，且命中后按实际掉血的 1/2 施加内伤。',
    build:p=>{ p.onPlay=[
      {kind:'enchant_next_attack',count:1,amount:{base:6},ignoreDef:true,thenSteps:[
        {kind:'buff',target:'enemy',buffId:100,amount:{base:0,scaleOp:'+',scaleSource:'last_delta',scaleNumerator:1,scaleDenominator:2}}
      ]}
    ]; } },
  { id:'dinghun', cat:'ctrl', title:'🧊 七星定魂（停止敌方1回合）', desc:'施加1层原生「无法行动(321)」，敌方跳过整个回合，同时己方加防。',
    build:p=>{ p.onPlay=[
      {kind:'skip_turn',target:'enemy',amount:{base:1}},
      {kind:'def',target:'self',amount:{base:6}}
    ]; } },
  { id:'dragon_cap', cat:'sus', title:'🐉 返虚龙（再动上限+1）', desc:'获得原生「龙(388)」状态，本场每回合再次行动次数上限+1，且本牌再次行动。',
    build:p=>{ p.onPlay=[
      {kind:'buff',target:'self',buffId:388,amount:{base:1}},
      {kind:'action_again_cap',target:'self',scope:'battle',amount:{base:1}},
      {kind:'action_again',target:'self',amount:{base:1}}
    ]; } },
  { id:'transfer_debuff', cat:'ctrl', title:'🔄 转移自身全部负面反击', desc:'将自身全部负面状态转移给敌方，每转移1层额外造成2点直伤。',
    build:p=>{ p.onPlay=[
      {kind:'transfer_buff',target:'enemy',transferMode:'all_debuffs',amount:{base:0}},
      {kind:'direct_damage',target:'enemy',amount:{base:0,scaleOp:'+',scaleSource:'last_delta',scaleNumerator:2,scaleDenominator:1}}
    ]; } },
  { id:'debuff_formula', cat:'atk', title:'🧮 负面计数四则公式斩杀', desc:'公式攻击：(敌全负面×2 + 敌内伤) + 敌负面种类×3。',
    build:p=>{ p.onPlay=[
      {kind:'attack',target:'enemy',count:1,amount:{base:0,formula:'enemy_debuff * 2 + enemy_neishang + enemy_debuff_types * 3'}}
    ]; } },
  { id:'odd_even', cat:'atk', title:'⚖ 奇数格进攻 / 偶数格加防', desc:'奇数格(1/3/5/7)造成10攻；偶数格(2/4/6/8)加10防并灵气+1。',
    build:p=>{ p.onPlay=[
      {kind:'if',condition:{kind:'slot_odd'},thenSteps:[{kind:'attack',target:'enemy',count:1,amount:{base:10}}],
       elseSteps:[{kind:'def',target:'self',amount:{base:10}},{kind:'anima',target:'self',amount:{base:1}}]}
    ]; } },
  { id:'xianji_charge', cat:'spec', title:'⚡ 先机免耗 + 蓄灵 + 后招', desc:'蓄灵+2，先机不耗灵气并加3剑意；后招触发8×2攻。',
    build:p=>{ p.chargeQi=2;
      p.costWaives=[{waiveTarget:'anima',condition:{kind:'xianji'}}];
      p.onPlay=[
        {kind:'if',condition:{kind:'xianji'},thenSteps:[{kind:'buff',target:'self',buffId:6,amount:{base:3}}],elseSteps:[]},
        {kind:'if',condition:{kind:'houzhao'},thenSteps:[{kind:'attack',target:'enemy',count:2,amount:{base:8}}],elseSteps:[{kind:'attack',target:'enemy',count:1,amount:{base:8}}]}
      ]; } },
  { id:'refine_plant', cat:'spec', title:'🌿 灵植炼化开局生效', desc:'牌型设为炼化：备战期炼化后，对局开始自动给敌方施加2层虚弱并己方加5防。',
    cardType:'Refine',
    build:p=>{ p.onRefine=[
      {kind:'buff',target:'enemy',buffId:101,amount:{base:2}},
      {kind:'def',target:'self',amount:{base:5}}
    ]; } },
  { id:'opening_passive', cat:'spec', title:'🌅 开局亮牌 + 牌组被动', desc:'开局原生亮牌给敌方施加2层破绽，且无需打出每回合开始加4防。',
    build:p=>{ p.onOpening=[{kind:'buff',target:'enemy',buffId:102,amount:{base:2}}];
      p.triggers=[{timing:'turn_start',filterName:'',maxTriggers:0,passiveInDeck:true,steps:[{kind:'def',target:'self',amount:{base:4}}]}]; } }
];

// ── 积木摘要 & 原生 Buff 下拉 ──────────────────────────────────────
function buffNameById(id){
  const b = (state.buffs||[]).find(x=>x.id===id);
  return b ? b.name : ('状态#'+id);
}
function buildBuffOptionsHtml(selectedId){
  const grpOrder = [['buff','正面增益'],['debuff','负面/控制'],['wuxing','五行激活'],['next_card','下张牌/下次攻击'],['special','崩拳/粽子/马牌'],['sustain','原版心法']];
  const byCat = {};
  let found = false;
  (state.buffs||[]).forEach(b=>{
    if (b.id===selectedId) found=true;
    (byCat[b.category] = byCat[b.category]||[]).push(b);
  });
  let html = '';
  if (!found && selectedId > 0) html += `<option value="${selectedId}" selected>自定义 Buff #${selectedId}</option>`;
  for (const [k,lbl] of grpOrder) {
    const arr = byCat[k]; if (!arr || !arr.length) continue;
    html += `<optgroup label="${lbl}">` + arr.map(b=>`<option value="${b.id}" ${b.id===selectedId?'selected':''}>${esc(b.name)} (${b.id})</option>`).join('') + '</optgroup>';
  }
  return html;
}
function exprSummary(e){
  if (!e) return '0';
  if (e.formula && e.formula.trim()) return `公式(${e.formula.trim()})`;
  let s = String(e.base||0);
  if (e.scaleSource && e.scaleSource !== 'none') {
    const src = e.scaleSource==='keyword_play_count' ? (e.scaleFilter?`用过「${e.scaleFilter}」`:'已用牌数')
      : (e.scaleSource==='unique_keyword_play_count' ? (e.scaleFilter?`不同「${e.scaleFilter}」种数`:'不同牌种数')
      : (e.scaleSource==='deck_keyword_count' ? (e.scaleFilter?`卡组「${e.scaleFilter}」`:'卡组牌数')
      : (e.scaleSource==='self_buff'?buffNameById(e.scaleBuffId||6)
      : (e.scaleSource==='enemy_buff'?('敌'+buffNameById(e.scaleBuffId||100))
      : ((SCALE_SOURCES.find(x=>x[0]===e.scaleSource)||['',''])[1].replace(/^[^\u4e00-\u9fa5]+/,''))))));
    const op = e.scaleOp||'+';
    const mul = (e.scaleNumerator&&e.scaleNumerator!==1)?('×'+e.scaleNumerator):'';
    const div = (e.scaleDenominator&&e.scaleDenominator>1)?('÷'+e.scaleDenominator):'';
    s = (e.base?`${s}${op}`:(op==='+'?'':op)) + src + mul + div;
  }
  return s;
}
function stepSummary(s){
  const k = s.kind, who = s.target==='enemy'?'敌':'己', v = exprSummary(s.amount);
  if (k==='attack') return `${v}攻${(s.count>1|| (s.countExpr&&s.countExpr.scaleSource!=='none'))?'×'+(s.countExpr&&s.countExpr.scaleSource!=='none'?exprSummary(s.countExpr):s.count):''}${s.ignoreDef?'·无视防':''}`;
  if (k==='def') return `${who}防+${v}`;
  if (k==='anima') return `${who}灵气+${v}`;
  if (k==='heal') return `${who}回血${v}`;
  if (k==='direct_damage') return s.scope==='hit_def' ? `对${who}造${v}伤` : `${who}失血${v}`;
  if (k==='lose_hp_max_hp') return `减${who}${v}血及上限`;
  if (k==='buff') return `${who}[${buffNameById(s.buffId||6)}] ${s.raiseTo?'加至':''}${v}${s.noOverflowDef?'·不转防':''}`;
  if (k==='card_atk_mod') return s.scope==='convert_hp_max' ? `每${s.count||2}攻→减${v}血上限` : `本牌攻+${v}`;
  if (k==='stat_alias') return `${s.spendResource==='def'?'防':(s.spendResource==='hp'?'血':(s.spendResource==='tipo'?'体魄':'灵气'))}→${buffNameById(s.buffId||10)}${s.durationTurns>0?'·'+s.durationTurns+'回':''}`;
  if (k==='cost_sub') return `「${s.filterName||'任意'}」改耗${v}${s.spendResource==='buff'?buffNameById(s.buffId||2):s.spendResource}${s.durationTurns>0?'·'+s.durationTurns+'回':''}`;
  if (k==='add_trigger') return `${s.timing==='on_def_loss'?('每失'+v+'防'):((s.timing==='on_gain'||s.timing==='enemy_on_gain')?((s.timing==='enemy_on_gain'?'敌':'')+'获'+(s.filterName||'增益')):s.timing)}${s.maxTriggers>0?'·限'+s.maxTriggers+'次':''}${s.durationTurns>0?'·'+s.durationTurns+'回':''}`;
  if (k==='damage_reduce') return `${who}下${s.count||1}次受伤-${v}`;
  if (k==='activate_next_wuxing') return '激活后1格五行';
  if (k==='activate_unattacked_wuxing') return '激活未攻牌五行';
  if (k==='add_xingwei') return s.scope==='next'?'后1格加星位':(s.scope==='prev'?'前1格加星位':'当前格加星位');
  if (k==='growth') return `本牌成长+${v}`;
  if (k==='jump_slot') return s.jumpMode==='prev'?`跳回上${v}张`:(s.jumpMode==='next'?`跳过下${v}张`:(s.jumpMode==='keyword'?`跳至「${s.filterName||'?'}」`:`跳至第${v}张`));
  if (k==='skip_turn') return `${who}无法行动${v}回合`;
  if (k==='action_again') return '再次行动';
  if (k==='if') return '条件分支 IF';
  if (k==='enchant_next') return `${s.beforeCard?'前·':''}下${s.count||1}张「${s.filterName||'任意'}」附魔`;
  if (k==='enchant_next_attack') return `下${s.count||1}次${s.filterName?'「'+s.filterName+'」':''}攻+${v}`;
  if (k==='transfer_buff') return '转移状态→'+who;
  return (STEP_KINDS.find(x=>x[0]===k)||['',k])[1];
}
function hasAdvancedExpr(s){
  const a = s.amount || {};
  return !!(a.formula || (a.scaleSource && a.scaleSource!=='none') || (a.scaleSource2 && a.scaleSource2!=='none')
    || (s.countExpr && s.countExpr.scaleSource && s.countExpr.scaleSource!=='none')
    || (s.randomMaxExpr && (s.randomMaxExpr.formula || (s.randomMaxExpr.scaleSource && s.randomMaxExpr.scaleSource!=='none')))
    || s.ignoreDef || (s.qiShiMult>1) || (s.jianYiMult>1) || (s.randomMax>0));
}

// ── 通用积木工厂与渲染器 ───────────────────────────────────────────
function makeDefaultStep(kind){
  const enemyDef = ['attack','direct_damage','lose_hp_max_hp','skip_turn','skip_next_card','transfer_buff','debuff_potency'].includes(kind);
  const s = {
    kind, target: enemyDef?'enemy':'self',
    amount:{ base: kind==='attack'?6:(kind==='def'||kind==='damage_reduce'?5:(kind==='heal'||kind==='max_hp'?5:(kind==='growth'||kind==='lose_hp_max_hp'||kind==='add_trigger'?3:(kind==='debuff_potency'?20:1)))),
             scaleOp:'+', scaleSource:'none', scaleBuffId:6, scaleFilter:'', scaleNumerator:1, scaleDenominator:1, scaleCap:0, consumeSource:false,
             scaleOp2:'+', scaleSource2:'none', scaleBuffId2:100, scaleFilter2:'', scaleNumerator2:1, scaleDenominator2:1, formula:'' },
    count: kind==='card_atk_mod'?2:1, randomMax:0, ignoreDef:false, qiShiMult:1, jianYiMult:1,
    buffId: kind==='stat_alias'?10:(kind==='cost_sub'?2:(kind==='buff'?6:100)),
    spendResource: kind==='stat_alias'?'anima':'buff', spendMode:'exact',
    filterName: kind==='cost_sub'?'木灵':'', passThroughLianBeng:true, beforeCard:false, noOverflowDef:false, sharedKey:'', transferMode:'all_debuffs', potencyTarget:'pozhan',
    scope: kind==='card_atk_mod'?'add_atk':(kind==='direct_damage'?'reduce_hp':(kind==='add_xingwei'?'self':'battle')),
    swapMode:'next', jumpMode:'slot', gridA:1, gridB:2,
    raiseTo:false, durationTurns:(kind==='stat_alias'||kind==='cost_sub')?3:(kind==='add_trigger'?4:0), maxTriggers:0, timing:'on_def_loss',
    condition:{ kind:'lianyun', op:'>=', stat:'hp', buffId:6, threshold:1, textArg:'', negate:false },
    useWaiveCondition:false, thenSteps:[], elseSteps:[]
  };
  if (kind==='if') s.thenSteps.push(makeDefaultStep('attack'));
  if (kind==='repeat') { s.amount.base=2; s.thenSteps.push(makeDefaultStep('attack')); }
  if (kind==='spend') { s.buffId=1; s.amount.base=1; s.thenSteps.push(makeDefaultStep('attack')); }
  if (kind==='enchant_next') { s.filterName='崩拳'; s.thenSteps.push(makeDefaultStep('attack')); }
  if (kind==='enchant_next_attack') { s.amount.base=5; }
  if (kind==='add_trigger') { const d=makeDefaultStep('direct_damage'); d.scope='hit_def'; d.amount.base=1; s.thenSteps.push(d); }
  return s;
}
function addStepTo(listKey, kind){
  const p = getPlan(curStar);
  p[listKey].push(makeDefaultStep(kind));
  dirty=true; bindStarToUi();
}

function renderStepList(container, steps, depth, keyPrefix, emptyText){
  container.innerHTML = '';
  if (!Array.isArray(steps) || !steps.length) {
    if (emptyText) container.innerHTML = `<div class="empty-hint">${emptyText}</div>`;
    return;
  }
  steps.forEach((s, idx)=>{
    if (!s.amount) s.amount = { base:0, scaleOp:'+', scaleSource:'none', scaleBuffId:6, scaleFilter:'', scaleNumerator:1, scaleDenominator:1, scaleCap:0, consumeSource:false, scaleOp2:'+', scaleSource2:'none', scaleBuffId2:100, scaleFilter2:'', scaleNumerator2:1, scaleDenominator2:1, formula:'' };
    if (!s.condition) s.condition = { kind:'lianyun', op:'>=', stat:'hp', buffId:6, threshold:1, textArg:'', negate:false };
    if (!Array.isArray(s.thenSteps)) s.thenSteps = [];
    if (!Array.isArray(s.elseSteps)) s.elseSteps = [];
    const k = s.kind, stepKey = `${keyPrefix}_${idx}`;
    const card = document.createElement('div');
    const cls = k==='attack'||k==='lose_hp_max_hp'||k==='card_atk_mod'?'kind-attack':(k==='def'||k==='anima'||k==='stat_alias'?'kind-def':(k==='if'?'kind-if':(k==='spend'||k==='cost_sub'?'kind-spend':(k==='repeat'?'kind-repeat':(k==='enchant_next'||k==='enchant_next_attack'||k==='add_trigger'?'kind-enchant':(k==='skip_turn'||k==='jump_slot'||k==='skip_next_card'||k==='transfer_buff'?'kind-control':'kind-buff'))))));
    card.className = 'step-card ' + cls;

    const noTarget = ['if','repeat','spend','enchant_next','enchant_next_attack','action_again','growth','add_xingwei','upgrade_deck_card','card_atk_mod','cost_sub','add_trigger','activate_next_wuxing','activate_unattacked_wuxing'].includes(k);
    const noAmount = ['if','action_again','add_xingwei','reverse_order','swap_cards','remove_buff','enchant_next','halve_debuffs','stat_alias','activate_next_wuxing','activate_unattacked_wuxing'].includes(k);
    const needBuff = k==='buff'||k==='remove_buff'||(k==='transfer_buff'&&s.transferMode==='specific');
    const showScaleBtn = !noAmount || k==='attack';
    const scaleExpanded = openScalingKeys.has(stepKey) || hasAdvancedExpr(s);

    const head = document.createElement('div');
    head.className = 'step-head';

    // 1. 动作类型下拉
    const selK = document.createElement('select');
    selK.innerHTML = STEP_KINDS.map(([val,lbl])=>`<option value="${val}" ${val===k?'selected':''}>${lbl}</option>`).join('');
    selK.onchange = ()=>{ const fresh=makeDefaultStep(selK.value); steps[idx]=fresh; dirty=true; bindStarToUi(); };
    head.appendChild(selK);

    // 2. 目标
    if (!noTarget) {
      const selT = document.createElement('select');
      const selfLbl = k==='transfer_buff'?'夺取→自身':'自身', enLbl = k==='transfer_buff'?'转移→敌方':'敌方';
      selT.innerHTML = `<option value="self" ${s.target==='self'?'selected':''}>${selfLbl}</option><option value="enemy" ${s.target==='enemy'?'selected':''}>${enLbl}</option>`;
      selT.onchange = ()=>{ s.target=selT.value; dirty=true; bindStarToUi(); };
      head.appendChild(selT);
    }

    // 3. 类型专属主控件
    if (k==='transfer_buff') {
      const sm = document.createElement('select');
      sm.innerHTML = `<option value="all_debuffs" ${s.transferMode==='all_debuffs'?'selected':''}>全部负面</option><option value="one_debuff" ${s.transferMode==='one_debuff'?'selected':''}>N层负面</option><option value="specific" ${s.transferMode==='specific'?'selected':''}>指定Buff</option>`;
      sm.onchange = ()=>{ s.transferMode=sm.value; dirty=true; bindStarToUi(); };
      head.appendChild(sm);
    }
    if (k==='jump_slot') {
      const jm = document.createElement('select');
      jm.innerHTML = `<option value="slot" ${s.jumpMode==='slot'?'selected':''}>跳至第N张</option><option value="prev" ${s.jumpMode==='prev'?'selected':''}>跳回上N张</option><option value="next" ${s.jumpMode==='next'?'selected':''}>跳过下N张</option><option value="keyword" ${s.jumpMode==='keyword'?'selected':''}>跳至关键词牌</option>`;
      jm.onchange = ()=>{ s.jumpMode=jm.value; dirty=true; bindStarToUi(); };
      head.appendChild(jm);
      if (s.jumpMode==='keyword') {
        const kw = document.createElement('input'); kw.type='text'; kw.placeholder='关键词如：星弈/狂剑'; kw.style.width='120px'; kw.value=s.filterName||'';
        kw.onchange = ()=>{ s.filterName=kw.value; dirty=true; bindStarToUi(); };
        head.appendChild(kw);
      }
    }
    if (needBuff) {
      const sb = document.createElement('select'); sb.style.maxWidth='175px';
      sb.innerHTML = buildBuffOptionsHtml(s.buffId||6);
      sb.onchange = ()=>{ s.buffId=+sb.value||6; dirty=true; bindStarToUi(); };
      head.appendChild(sb);
      const bi = document.createElement('input'); bi.type='number'; bi.className='num-xs'; bi.title='直接输入任意原生 Buff ID (1..20084)'; bi.value=s.buffId||6;
      bi.onchange = ()=>{ s.buffId=Math.max(1,+bi.value||6); dirty=true; bindStarToUi(); };
      head.appendChild(bi);
      if (k==='buff') {
        const rm = document.createElement('select');
        rm.innerHTML = `<option value="0" ${!s.raiseTo?'selected':''}>增减</option><option value="1" ${s.raiseTo?'selected':''}>加至</option>`;
        rm.onchange = ()=>{ s.raiseTo=rm.value==='1'; dirty=true; bindStarToUi(); };
        head.appendChild(rm);
        if ((s.buffId||6) === 16) {
          const nof = document.createElement('label'); nof.className='inline'; nof.style.fontSize='11px';
          nof.innerHTML = `<input type="checkbox" ${s.noOverflowDef?'checked':''}/>溢出不转防`;
          nof.querySelector('input').onchange = e=>{ s.noOverflowDef=e.target.checked; dirty=true; bindStarToUi(); };
          head.appendChild(nof);
        }
      }
    }
    if (k==='add_xingwei') {
      const xs = document.createElement('select');
      xs.innerHTML = `<option value="self" ${(s.scope||'self')==='self'?'selected':''}>当前格</option><option value="next" ${s.scope==='next'?'selected':''}>后1格(顺反转)</option><option value="prev" ${s.scope==='prev'?'selected':''}>前1格</option>`;
      xs.onchange = ()=>{ s.scope=xs.value; dirty=true; bindStarToUi(); };
      head.appendChild(xs);
    }
    if (k==='direct_damage') {
      const dm = document.createElement('select');
      dm.innerHTML = `<option value="reduce_hp" ${s.scope!=='hit_def'?'selected':''}>失去生命(无视防)</option><option value="hit_def" ${s.scope==='hit_def'?'selected':''}>造成伤害(可防挡)</option>`;
      dm.onchange = ()=>{ s.scope=dm.value; dirty=true; bindStarToUi(); };
      head.appendChild(dm);
    }
    if (k==='card_atk_mod') {
      const cm = document.createElement('select');
      cm.innerHTML = `<option value="add_atk" ${s.scope!=='convert_hp_max'?'selected':''}>本牌多N攻</option><option value="convert_hp_max" ${s.scope==='convert_hp_max'?'selected':''}>每X攻改为减生命及上限</option>`;
      cm.onchange = ()=>{ s.scope=cm.value; if(cm.value==='convert_hp_max'&&(!s.count||s.count<2))s.count=2; dirty=true; bindStarToUi(); };
      head.appendChild(cm);
      if (s.scope==='convert_hp_max') {
        const dn = document.createElement('input'); dn.type='number'; dn.min=1; dn.max=20; dn.className='num-xs'; dn.value=s.count||2; dn.title='每X攻';
        dn.onchange = ()=>{ s.count=Math.max(1,+dn.value||2); dirty=true; bindStarToUi(); };
        head.append(document.createTextNode('每'), dn, document.createTextNode('攻→减'));
      }
    }
    if (k==='stat_alias') {
      const sr = document.createElement('select');
      sr.innerHTML = [['anima','灵气'],['def','防御'],['hp','生命'],['tipo','体魄']].map(([v,l])=>`<option value="${v}" ${(s.spendResource||'anima')===v?'selected':''}>${l}</option>`).join('');
      sr.onchange = ()=>{ s.spendResource=sr.value; dirty=true; bindStarToUi(); };
      const sb = document.createElement('select'); sb.style.maxWidth='140px'; sb.innerHTML=buildBuffOptionsHtml(s.buffId||10);
      sb.onchange = ()=>{ s.buffId=+sb.value||10; dirty=true; bindStarToUi(); };
      const du = document.createElement('input'); du.type='number'; du.min=0; du.max=99; du.className='num-xs'; du.value=s.durationTurns||0; du.title='持续回合(0=本场)';
      du.onchange = ()=>{ s.durationTurns=Math.max(0,+du.value||0); dirty=true; bindStarToUi(); };
      head.append(sr, document.createTextNode('视为'), sb, document.createTextNode('持续'), du, document.createTextNode('回'));
    }
    if (k==='cost_sub') {
      const fl = document.createElement('input'); fl.type='text'; fl.placeholder='牌名含(空=任意)'; fl.style.width='100px'; fl.value=s.filterName||'';
      fl.onchange = ()=>{ s.filterName=fl.value; dirty=true; bindStarToUi(); };
      const sr = document.createElement('select');
      sr.innerHTML = [['buff','Buff'],['hp','生命'],['def','防御'],['tipo','体魄']].map(([v,l])=>`<option value="${v}" ${(s.spendResource||'buff')===v?'selected':''}>${l}</option>`).join('');
      sr.onchange = ()=>{ s.spendResource=sr.value; dirty=true; bindStarToUi(); };
      head.append(fl, document.createTextNode('改耗'), sr);
      if ((s.spendResource||'buff')==='buff') {
        const sb = document.createElement('select'); sb.style.maxWidth='125px'; sb.innerHTML=buildBuffOptionsHtml(s.buffId||2);
        sb.onchange = ()=>{ s.buffId=+sb.value||2; dirty=true; bindStarToUi(); };
        head.appendChild(sb);
      }
      const du = document.createElement('input'); du.type='number'; du.min=0; du.max=99; du.className='num-xs'; du.value=s.durationTurns||0; du.title='持续回合(0=本场)';
      du.onchange = ()=>{ s.durationTurns=Math.max(0,+du.value||0); dirty=true; bindStarToUi(); };
      head.append(document.createTextNode('持续'), du, document.createTextNode('回·量'));
    }
    if (k==='add_trigger') {
      const st = document.createElement('select');
      st.innerHTML = TRIG_TIMINGS.map(([v,l])=>`<option value="${v}" ${(s.timing||'on_def_loss')===v?'selected':''}>${l}</option>`).join('');
      st.onchange = ()=>{ s.timing=st.value; dirty=true; bindStarToUi(); };
      head.appendChild(st);
      if (['before_card','after_card','enemy_before_card','enemy_after_card','on_gain','enemy_on_gain'].includes(s.timing)) {
        const fl = document.createElement('input'); fl.type='text'; fl.style.width='110px';
        fl.placeholder = (s.timing==='on_gain'||s.timing==='enemy_on_gain')?'如 anima|buff:3':'关键词/耗生命/耗尽灵气'; fl.value=s.filterName||'';
        fl.onchange = ()=>{ s.filterName=fl.value; dirty=true; };
        head.appendChild(fl);
      }
      const du = document.createElement('input'); du.type='number'; du.min=0; du.max=99; du.className='num-xs'; du.value=s.durationTurns||0; du.title='持续回合(0=本场)';
      du.onchange = ()=>{ s.durationTurns=Math.max(0,+du.value||0); dirty=true; bindStarToUi(); };
      const mx = document.createElement('input'); mx.type='number'; mx.min=0; mx.max=99; mx.className='num-xs'; mx.value=s.maxTriggers||0; mx.title='限触发次数(0=不限)';
      mx.onchange = ()=>{ s.maxTriggers=Math.max(0,+mx.value||0); dirty=true; bindStarToUi(); };
      const sk = document.createElement('input'); sk.type='text'; sk.style.width='76px'; sk.placeholder='共享防重键'; sk.title='同名每回合共享最多1次'; sk.value=s.sharedKey||'';
      sk.onchange = ()=>{ s.sharedKey=sk.value; dirty=true; };
      head.append(document.createTextNode('持续'), du, document.createTextNode('回·限'), mx, sk, document.createTextNode(s.timing==='on_def_loss'?'阈值':'传值'));
    }
    if (k==='damage_reduce') {
      const cn = document.createElement('input'); cn.type='number'; cn.min=1; cn.max=20; cn.className='num-xs'; cn.value=s.count||1; cn.title='生效次数';
      cn.onchange = ()=>{ s.count=Math.max(1,+cn.value||1); dirty=true; bindStarToUi(); };
      head.append(document.createTextNode('下'), cn, document.createTextNode('次 减'));
    }
    if (k==='debuff_potency') {
      const sp = document.createElement('select');
      sp.innerHTML = `<option value="xuruo" ${s.potencyTarget==='xuruo'?'selected':''}>虚弱%</option><option value="pozhan" ${s.potencyTarget==='pozhan'?'selected':''}>破绽%</option>`;
      sp.onchange = ()=>{ s.potencyTarget=sp.value; dirty=true; bindStarToUi(); };
      head.appendChild(sp);
    }
    if (k==='action_again_cap') {
      const sc = document.createElement('select');
      sc.innerHTML = `<option value="battle" ${s.scope!=='turn'?'selected':''}>本场每回合</option><option value="turn" ${s.scope==='turn'?'selected':''}>仅本回合</option>`;
      sc.onchange = ()=>{ s.scope=sc.value; dirty=true; };
      head.appendChild(sc);
    }
    if (k==='swap_cards') {
      const sw = document.createElement('select');
      sw.innerHTML = `<option value="next" ${s.swapMode==='next'?'selected':''}>与下一格</option><option value="prev" ${s.swapMode==='prev'?'selected':''}>与上一格</option><option value="first_last" ${s.swapMode==='first_last'?'selected':''}>首尾两格</option><option value="custom" ${s.swapMode==='custom'?'selected':''}>指定格A↔B</option>`;
      sw.onchange = ()=>{ s.swapMode=sw.value; dirty=true; bindStarToUi(); };
      head.appendChild(sw);
      if (s.swapMode==='custom') {
        const ga=document.createElement('input'); ga.type='number'; ga.min=1; ga.max=8; ga.className='num-xs'; ga.value=s.gridA||1; ga.onchange=()=>{s.gridA=+ga.value||1;dirty=true;};
        const gb=document.createElement('input'); gb.type='number'; gb.min=1; gb.max=8; gb.className='num-xs'; gb.value=s.gridB||2; gb.onchange=()=>{s.gridB=+gb.value||2;dirty=true;};
        head.append(ga, document.createTextNode('↔'), gb);
      }
    }
    if (k==='enchant_next') {
      const fl = document.createElement('input'); fl.type='text'; fl.placeholder='牌名过滤(空=任意)'; fl.style.width='126px'; fl.value=s.filterName||'';
      fl.onchange = ()=>{ s.filterName=fl.value; dirty=true; bindStarToUi(); };
      const cn = document.createElement('input'); cn.type='number'; cn.min=1; cn.max=8; cn.className='num-xs'; cn.value=s.count||1; cn.title='生效张数';
      cn.onchange = ()=>{ s.count=Math.max(1,+cn.value||1); dirty=true; bindStarToUi(); };
      const pt = document.createElement('label'); pt.className='inline'; pt.style.fontSize='11.5px';
      pt.innerHTML = `<input type="checkbox" ${s.passThroughLianBeng!==false?'checked':''}/> 崩拳·连顺延`;
      pt.querySelector('input').onchange = e=>{ s.passThroughLianBeng=e.target.checked; dirty=true; };
      const bc = document.createElement('label'); bc.className='inline'; bc.style.fontSize='11.5px';
      bc.innerHTML = `<input type="checkbox" ${s.beforeCard?'checked':''}/> 出牌前生效`;
      bc.querySelector('input').onchange = e=>{ s.beforeCard=e.target.checked; dirty=true; bindStarToUi(); };
      head.append(fl, document.createTextNode('×'), cn, pt, bc);
    }
    if (k==='enchant_next_attack') {
      const fl = document.createElement('input'); fl.type='text'; fl.placeholder='限关键词(空=任意)'; fl.style.width='105px'; fl.value=s.filterName||'';
      fl.onchange = ()=>{ s.filterName=fl.value; dirty=true; bindStarToUi(); };
      const cn = document.createElement('input'); cn.type='number'; cn.min=1; cn.max=10; cn.className='num-xs'; cn.value=s.count||1; cn.title='攻击次数';
      cn.onchange = ()=>{ s.count=Math.max(1,+cn.value||1); dirty=true; };
      head.append(fl, document.createTextNode('下'), cn, document.createTextNode('次 伤+'));
    }
    if (k==='spend') {
      const sr = document.createElement('select');
      sr.innerHTML = `<option value="buff" ${s.spendResource==='buff'?'selected':''}>Buff</option><option value="anima" ${s.spendResource==='anima'?'selected':''}>灵气</option><option value="tipo" ${s.spendResource==='tipo'?'selected':''}>体魄</option><option value="hp" ${s.spendResource==='hp'?'selected':''}>生命</option><option value="def" ${s.spendResource==='def'?'selected':''}>防御</option>`;
      sr.onchange = ()=>{ s.spendResource=sr.value; dirty=true; bindStarToUi(); };
      const sm = document.createElement('select');
      sm.innerHTML = `<option value="exact" ${s.spendMode!=='upto'?'selected':''}>精确消耗</option><option value="upto" ${s.spendMode==='upto'?'selected':''}>至多/全部(0=全)</option>`;
      sm.onchange = ()=>{ s.spendMode=sm.value; dirty=true; };
      head.append(sr, sm);
      if (s.spendResource==='buff') {
        const sb=document.createElement('select'); sb.style.maxWidth='140px'; sb.innerHTML=buildBuffOptionsHtml(s.buffId||1);
        sb.onchange=()=>{ s.buffId=+sb.value||1; dirty=true; };
        head.appendChild(sb);
      }
    }

    // 4. 数值框（简单直观）
    if (!noAmount && !(k==='jump_slot' && s.jumpMode==='keyword') && !(k==='transfer_buff' && s.transferMode==='all_debuffs')) {
      const num = document.createElement('input');
      num.type='number'; num.className='num-sm'; num.value = s.amount.base||0;
      num.title = k==='jump_slot'?'格号(1..8)或张数':(k==='debuff_potency'?'变化百分比(如+20或-20)':'基础数值');
      num.onchange = ()=>{ s.amount.base=+num.value||0; dirty=true; bindStarToUi(); };
      head.appendChild(num);
      if (k==='attack') {
        const cnt = document.createElement('input'); cnt.type='number'; cnt.min=1; cnt.max=20; cnt.className='num-xs'; cnt.value=s.count||1; cnt.title='攻击段数';
        cnt.onchange = ()=>{ s.count=Math.max(1,+cnt.value||1); dirty=true; bindStarToUi(); };
        head.append(document.createTextNode('×'), cnt, document.createTextNode('段'));
      }
    }

    // 5. 简洁摘要 + 展开缩放/高级按钮 + 排序/删除
    const sp = document.createElement('div'); sp.className='spacer'; head.appendChild(sp);
    const sum = document.createElement('span'); sum.className='step-sum'; sum.textContent = stepSummary(s); head.appendChild(sum);

    if (showScaleBtn) {
      const btnSc = document.createElement('button');
      btnSc.className = 'xs' + (scaleExpanded?' on-pill':'');
      btnSc.textContent = scaleExpanded ? '⚡ 收起' : '⚡ 缩放/高级';
      btnSc.onclick = ()=>{ if(openScalingKeys.has(stepKey)) openScalingKeys.delete(stepKey); else openScalingKeys.add(stepKey); bindStarToUi(); };
      head.appendChild(btnSc);
    }
    if (idx > 0) { const b=document.createElement('button'); b.className='xs'; b.textContent='↑'; b.onclick=()=>{ [steps[idx-1],steps[idx]]=[steps[idx],steps[idx-1]]; dirty=true; bindStarToUi(); }; head.appendChild(b); }
    if (idx < steps.length-1) { const b=document.createElement('button'); b.className='xs'; b.textContent='↓'; b.onclick=()=>{ [steps[idx+1],steps[idx]]=[steps[idx],steps[idx+1]]; dirty=true; bindStarToUi(); }; head.appendChild(b); }
    const bDel = document.createElement('button'); bDel.className='xs danger'; bDel.textContent='×';
    bDel.onclick = ()=>{ steps.splice(idx,1); dirty=true; bindStarToUi(); };
    head.appendChild(bDel);
    card.appendChild(head);

    // 6. 条件行（IF 或 Spend 免耗条件）
    if (k==='if') card.appendChild(buildConditionRow(s.condition));
    if (k==='spend') {
      const wr = document.createElement('div'); wr.className='step-sub';
      wr.innerHTML = `<label class="inline" style="cursor:pointer;"><input type="checkbox" ${s.useWaiveCondition?'checked':''}/> 满足条件时免耗资源但仍走成功分支</label>`;
      wr.querySelector('input').onchange = e=>{ s.useWaiveCondition=e.target.checked; dirty=true; bindStarToUi(); };
      card.appendChild(wr);
      if (s.useWaiveCondition) card.appendChild(buildConditionRow(s.condition));
    }

    // 7. 折叠式「动态缩放 / 公式 / 攻击高级选项」面板（新手默认隐藏，不臃肿！）
    if (showScaleBtn && scaleExpanded) {
      card.appendChild(buildScalingPanel(s, k));
    }

    // 8. 嵌套子分支
    if (depth < 4 && ['if','spend','repeat','enchant_next','enchant_next_attack','halve_debuffs','add_trigger'].includes(k)) {
      const lbl = k==='if'?'满足条件时执行':(k==='spend'?'消耗成功时执行':(k==='repeat'?'每次重复执行':(k==='enchant_next'?'附加到目标牌的效果':(k==='enchant_next_attack'?'命中后附带效果（上次变动值=实际掉血）':(k==='add_trigger'?'触发时执行':'减半后追加效果')))));
      card.appendChild(buildBranchBox(lbl, s.thenSteps, depth+1, stepKey+'_t'));
      if (k==='if' || k==='spend') {
        card.appendChild(buildBranchBox(k==='if'?'否则执行（可选）':'资源不足时执行（可选）', s.elseSteps, depth+1, stepKey+'_e'));
      }
    }
    container.appendChild(card);
  });
}

function buildScalingPanel(s, k){
  const wrap = document.createElement('div');
  const e = s.amount;
  const row1 = document.createElement('div'); row1.className='step-sub';
  row1.innerHTML = `<span class="muted">动态缩放：</span>`;

  const op1 = document.createElement('select');
  op1.innerHTML = [['+','+ 加'],['-','- 减'],['*','× 乘'],['/','÷ 除']].map(([v,l])=>`<option value="${v}" ${(e.scaleOp||'+')===v?'selected':''}>${l}</option>`).join('');
  op1.onchange = ()=>{ e.scaleOp=op1.value; dirty=true; bindStarToUi(); };

  const src1 = document.createElement('select'); src1.style.maxWidth='190px';
  src1.innerHTML = SCALE_SOURCES.map(([v,l])=>`<option value="${v}" ${(e.scaleSource||'none')===v?'selected':''}>${l}</option>`).join('');
  src1.onchange = ()=>{ e.scaleSource=src1.value; dirty=true; bindStarToUi(); };
  row1.append(op1, src1);

  if (e.scaleSource==='self_buff' || e.scaleSource==='enemy_buff') {
    const sb=document.createElement('select'); sb.style.maxWidth='145px'; sb.innerHTML=buildBuffOptionsHtml(e.scaleBuffId||6);
    sb.onchange=()=>{ e.scaleBuffId=+sb.value||6; dirty=true; bindStarToUi(); };
    row1.appendChild(sb);
  }
  if (e.scaleSource==='keyword_play_count' || e.scaleSource==='unique_keyword_play_count' || e.scaleSource==='deck_keyword_count') {
    const sf=document.createElement('input'); sf.type='text'; sf.placeholder='关键词如：木灵/狂剑(空=全部)'; sf.style.width='145px'; sf.value=e.scaleFilter||'';
    sf.onchange=()=>{ e.scaleFilter=sf.value; dirty=true; bindStarToUi(); };
    row1.appendChild(sf);
  }
  if (e.scaleSource && e.scaleSource!=='none') {
    const n1=document.createElement('input'); n1.type='number'; n1.className='num-xs'; n1.value=e.scaleNumerator??1; n1.onchange=()=>{ e.scaleNumerator=+n1.value; dirty=true; bindStarToUi(); };
    const d1=document.createElement('input'); d1.type='number'; d1.min=1; d1.className='num-xs'; d1.value=e.scaleDenominator||1; d1.onchange=()=>{ e.scaleDenominator=Math.max(1,+d1.value||1); dirty=true; bindStarToUi(); };
    const cp=document.createElement('input'); cp.type='number'; cp.min=0; cp.className='num-xs'; cp.value=e.scaleCap||0; cp.title='上限(0=无限)'; cp.onchange=()=>{ e.scaleCap=Math.max(0,+cp.value||0); dirty=true; };
    const cs=document.createElement('label'); cs.className='inline'; cs.innerHTML=`<input type="checkbox" ${e.consumeSource?'checked':''}/>消耗来源`;
    cs.querySelector('input').onchange=ev=>{ e.consumeSource=ev.target.checked; dirty=true; };
    row1.append(document.createTextNode('×'), n1, document.createTextNode('÷'), d1, document.createTextNode('上限'), cp, cs);
  }

  // 双源四则 & 公式按钮
  const hasT2 = !!(e.scaleSource2 && e.scaleSource2!=='none');
  const btnT2 = document.createElement('button'); btnT2.className='xs'+(hasT2?' on-pill':''); btnT2.textContent=hasT2?'双源四则 ✓':'+ 双源四则';
  btnT2.onclick = ()=>{ e.scaleSource2 = hasT2 ? 'none' : 'enemy_debuff_count'; dirty=true; bindStarToUi(); };
  const btnF = document.createElement('button'); btnF.className='xs'+(e.formula?' on-pill':''); btnF.textContent='🧮 自定义公式';
  btnF.onclick = ()=>{ if(!e.formula) e.formula='enemy_debuff * 2'; else e.formula=''; dirty=true; bindStarToUi(); };
  row1.append(btnT2, btnF);
  wrap.appendChild(row1);

  if (hasT2) {
    const row2 = document.createElement('div'); row2.className='step-sub';
    const op2 = document.createElement('select');
    op2.innerHTML = [['+','+ 加'],['-','- 减'],['*','× 乘'],['/','÷ 除']].map(([v,l])=>`<option value="${v}" ${(e.scaleOp2||'+')===v?'selected':''}>${l}</option>`).join('');
    op2.onchange = ()=>{ e.scaleOp2=op2.value; dirty=true; };
    const src2 = document.createElement('select'); src2.style.maxWidth='180px';
    src2.innerHTML = SCALE_SOURCES.filter(x=>x[0]!=='none').map(([v,l])=>`<option value="${v}" ${e.scaleSource2===v?'selected':''}>${l}</option>`).join('');
    src2.onchange = ()=>{ e.scaleSource2=src2.value; dirty=true; bindStarToUi(); };
    row2.append(document.createTextNode('第二项：'), op2, src2);
    if (e.scaleSource2==='self_buff' || e.scaleSource2==='enemy_buff') {
      const sb2=document.createElement('select'); sb2.style.maxWidth='140px'; sb2.innerHTML=buildBuffOptionsHtml(e.scaleBuffId2||100);
      sb2.onchange=()=>{ e.scaleBuffId2=+sb2.value||100; dirty=true; };
      row2.appendChild(sb2);
    }
    if (e.scaleSource2==='keyword_play_count' || e.scaleSource2==='unique_keyword_play_count' || e.scaleSource2==='deck_keyword_count') {
      const sf2=document.createElement('input'); sf2.type='text'; sf2.style.width='120px'; sf2.placeholder='关键词'; sf2.value=e.scaleFilter2||'';
      sf2.onchange=()=>{ e.scaleFilter2=sf2.value; dirty=true; };
      row2.appendChild(sf2);
    }
    const n2=document.createElement('input'); n2.type='number'; n2.className='num-xs'; n2.value=e.scaleNumerator2??1; n2.onchange=()=>{ e.scaleNumerator2=+n2.value; dirty=true; };
    const d2=document.createElement('input'); d2.type='number'; d2.min=1; d2.className='num-xs'; d2.value=e.scaleDenominator2||1; d2.onchange=()=>{ e.scaleDenominator2=Math.max(1,+d2.value||1); dirty=true; };
    row2.append(document.createTextNode('×'), n2, document.createTextNode('÷'), d2);
    wrap.appendChild(row2);
  }

  if (e.formula) {
    const fr = document.createElement('div'); fr.className='formula-row';
    const inp = document.createElement('input'); inp.type='text'; inp.style.width='100%'; inp.style.fontFamily='Consolas,monospace';
    inp.placeholder='例：3 + kuangjian * 2 或 (enemy_debuff + enemy_neishang) / 2'; inp.value=e.formula;
    inp.onchange = ()=>{ e.formula=inp.value; dirty=true; bindStarToUi(); };
    const chips = document.createElement('div'); chips.className='inline';
    chips.innerHTML = '<span class="muted">插入变量：</span>' + FORMULA_CHIPS.map(([code,lbl])=>`<button class="xs" type="button" data-c="${code}">${lbl}</button>`).join('');
    chips.querySelectorAll('button').forEach(b=>b.onclick=()=>{ inp.value=(inp.value?inp.value+' + ':'')+b.dataset.c; e.formula=inp.value; dirty=true; });
    fr.append(inp, chips);
    wrap.appendChild(fr);
  }

  // 攻击 / 下次攻击专属选项
  if (k==='attack' || k==='enchant_next_attack') {
    const ar = document.createElement('div'); ar.className='step-sub';
    ar.innerHTML = `<label class="inline"><input type="checkbox" ${s.ignoreDef?'checked':''}/> 无视防御</label>
      <span class="muted">气势倍率</span><input type="number" min="1" max="5" class="num-xs" value="${s.qiShiMult||1}"/>
      <span class="muted">剑意倍率</span><input type="number" min="1" max="5" class="num-xs" value="${s.jianYiMult||1}"/>`;
    const inps = ar.querySelectorAll('input');
    inps[0].onchange = ()=>{ s.ignoreDef=inps[0].checked; dirty=true; bindStarToUi(); };
    inps[1].onchange = ()=>{ s.qiShiMult=Math.max(1,+inps[1].value||1); dirty=true; };
    inps[2].onchange = ()=>{ s.jianYiMult=Math.max(1,+inps[2].value||1); dirty=true; };

    if (k==='attack') {
      const rm = document.createElement('input'); rm.type='number'; rm.min=0; rm.className='num-xs'; rm.value=s.randomMax||0; rm.title='随机上限(0=固定)';
      rm.onchange = ()=>{ s.randomMax=Math.max(0,+rm.value||0); dirty=true; };
      const hasDC = !!(s.countExpr && s.countExpr.scaleSource && s.countExpr.scaleSource!=='none');
      const btnDC = document.createElement('button'); btnDC.className='xs'+(hasDC?' on-pill':''); btnDC.textContent=hasDC?'动态段数 ✓':'+ 动态段数';
      btnDC.onclick = ()=>{
        if (hasDC) s.countExpr = null;
        else s.countExpr = { base:1, scaleOp:'+', scaleSource:'keyword_play_count', scaleFilter:'狂剑', scaleNumerator:1, scaleDenominator:1 };
        dirty=true; bindStarToUi();
      };
      ar.append(document.createTextNode('随机上限'), rm, btnDC);
    }
    wrap.appendChild(ar);

    if (k==='attack' && s.countExpr && s.countExpr.scaleSource && s.countExpr.scaleSource!=='none') {
      const ce = s.countExpr;
      const dcr = document.createElement('div'); dcr.className='step-sub';
      dcr.innerHTML = `<span class="muted">动态段数：基础</span><input type="number" class="num-xs" value="${ce.base||1}"/> + `;
      dcr.querySelector('input').onchange = ev=>{ ce.base=+ev.target.value||1; dirty=true; bindStarToUi(); };
      const ds = document.createElement('select'); ds.style.maxWidth='175px';
      ds.innerHTML = SCALE_SOURCES.filter(x=>x[0]!=='none').map(([v,l])=>`<option value="${v}" ${ce.scaleSource===v?'selected':''}>${l}</option>`).join('');
      ds.onchange = ()=>{ ce.scaleSource=ds.value; dirty=true; bindStarToUi(); };
      dcr.appendChild(ds);
      if (ce.scaleSource==='keyword_play_count' || ce.scaleSource==='deck_keyword_count') {
        const df=document.createElement('input'); df.type='text'; df.style.width='110px'; df.placeholder='关键词如：狂剑'; df.value=ce.scaleFilter||'';
        df.onchange=()=>{ ce.scaleFilter=df.value; dirty=true; bindStarToUi(); };
        dcr.appendChild(df);
      }
      const dn=document.createElement('input'); dn.type='number'; dn.className='num-xs'; dn.value=ce.scaleNumerator||1; dn.onchange=()=>{ ce.scaleNumerator=+dn.value||1; dirty=true; };
      const dd=document.createElement('input'); dd.type='number'; dd.min=1; dd.className='num-xs'; dd.value=ce.scaleDenominator||1; dd.onchange=()=>{ ce.scaleDenominator=Math.max(1,+dd.value||1); dirty=true; };
      dcr.append(document.createTextNode('×'), dn, document.createTextNode('÷'), dd);
      wrap.appendChild(dcr);
    }
  }
  if (k==='def' || k==='buff') {
    const rr = document.createElement('div'); rr.className='step-sub';
    const rm = document.createElement('input'); rm.type='number'; rm.min=0; rm.className='num-xs'; rm.value=s.randomMax||0; rm.title='固定随机上限(0=无)';
    rm.onchange = ()=>{ s.randomMax=Math.max(0,+rm.value||0); dirty=true; };
    const rmf = document.createElement('input'); rmf.type='text'; rmf.style.width='165px'; rmf.style.fontFamily='Consolas,monospace';
    rmf.placeholder='或动态上限公式如 3 + last_delta * 2'; rmf.value=(s.randomMaxExpr&&s.randomMaxExpr.formula)||'';
    rmf.onchange = ()=>{ const v=rmf.value.trim(); s.randomMaxExpr = v ? { base:0, formula:v } : null; dirty=true; };
    rr.append(document.createTextNode('随机上限：固定'), rm, document.createTextNode('或公式'), rmf);
    wrap.appendChild(rr);
  }
  return wrap;
}

function buildConditionRow(c){
  const row = document.createElement('div'); row.className='step-sub';
  const sel = document.createElement('select');
  sel.innerHTML = COND_KINDS.map(([v,l])=>`<option value="${v}" ${c.kind===v?'selected':''}>${l}</option>`).join('');
  sel.onchange = ()=>{ c.kind=sel.value; dirty=true; bindStarToUi(); };
  row.append(document.createTextNode('条件：'), sel);

  if (c.kind==='self_buff_cmp'||c.kind==='enemy_buff_cmp'||c.kind==='wuxing_active') {
    const sb=document.createElement('select'); sb.style.maxWidth='155px';
    sb.innerHTML=(c.kind==='wuxing_active'?'<option value="0">任意五行</option>':'')+buildBuffOptionsHtml(c.buffId||6);
    sb.onchange=()=>{ c.buffId=+sb.value||0; dirty=true; };
    row.appendChild(sb);
    if (c.kind==='wuxing_active') {
      const wx=document.createElement('input'); wx.type='text'; wx.placeholder='或多五行如 fire|earth'; wx.style.width='115px'; wx.value=c.textArg||'';
      wx.onchange=()=>{ c.textArg=wx.value; dirty=true; };
      row.appendChild(wx);
    }
  }
  if (c.kind==='self_stat_cmp'||c.kind==='enemy_stat_cmp') {
    const st=document.createElement('select');
    st.innerHTML=[['hp','生命'],['hp_pct','生命%'],['max_hp','生命上限'],['def','防御'],['anima','灵气'],['tipo','体魄'],['debuff_count','负面总层'],['debuff_types','负面种类'],['wuxing_count','五行数'],['zongzi_count','粽子数']].map(([v,l])=>`<option value="${v}" ${c.stat===v?'selected':''}>${l}</option>`).join('');
    st.onchange=()=>{ c.stat=st.value; dirty=true; };
    row.appendChild(st);
  }
  if (c.kind==='neighbor_name') {
    const dir=document.createElement('select');
    dir.innerHTML=`<option value="prev" ${c.stat==='prev'?'selected':''}>上一格</option><option value="next" ${c.stat==='next'?'selected':''}>下一格</option><option value="either" ${c.stat==='either'?'selected':''}>相邻任意一格</option><option value="skipped" ${c.stat==='skipped'?'selected':''}>刚跳过的牌</option>`;
    dir.onchange=()=>{ c.stat=dir.value; dirty=true; };
    const kw=document.createElement('input'); kw.type='text'; kw.placeholder='含关键词'; kw.style.width='100px'; kw.value=c.textArg||'';
    kw.onchange=()=>{ c.textArg=kw.value; dirty=true; };
    row.append(dir, kw);
  }
  if (c.kind==='formula_cmp') {
    const fm=document.createElement('input'); fm.type='text'; fm.placeholder='公式如 self_xingli * 4 - enemy_hp'; fm.style.width='175px'; fm.style.fontFamily='Consolas,monospace'; fm.value=c.textArg||'';
    fm.onchange=()=>{ c.textArg=fm.value; dirty=true; };
    row.appendChild(fm);
  }
  if (['self_buff_cmp','enemy_buff_cmp','self_stat_cmp','enemy_stat_cmp','last_delta_cmp','slot_index_cmp','turn_cmp','formula_cmp'].includes(c.kind)) {
    const op=document.createElement('select');
    op.innerHTML=['>=','>','==','<=','<'].map(o=>`<option value="${o}" ${c.op===o?'selected':''}>${o}</option>`).join('');
    op.onchange=()=>{ c.op=op.value; dirty=true; };
    const th=document.createElement('input'); th.type='number'; th.className='num-xs'; th.value=c.threshold??1;
    th.onchange=()=>{ c.threshold=+th.value||0; dirty=true; };
    row.append(op, th);
  } else if (c.kind==='gua_chance') {
    const th=document.createElement('input'); th.type='number'; th.min=1; th.max=99; th.className='num-xs'; th.value=c.threshold||50;
    th.onchange=()=>{ c.threshold=Math.min(99,Math.max(1,+th.value||50)); dirty=true; };
    row.append(th, document.createTextNode('%'));
  }
  const neg=document.createElement('label'); neg.className='inline'; neg.innerHTML=`<input type="checkbox" ${c.negate?'checked':''}/>取反`;
  neg.querySelector('input').onchange=ev=>{ c.negate=ev.target.checked; dirty=true; };
  row.appendChild(neg);
  return row;
}

function buildBranchBox(label, arr, depth, keyPrefix){
  const box = document.createElement('div'); box.className='branch-box';
  const hd = document.createElement('div'); hd.className='branch-label';
  hd.innerHTML = `<span>${label}</span>`;
  const btns = document.createElement('span'); btns.className='inline';
  [['attack','+攻'],['def','+防'],['buff','+Buff'],['anima','+灵'],['direct_damage','+伤'],['lose_hp_max_hp','+减血上限'],['card_atk_mod','+攻修正'],['stat_alias','+视为Buff'],['add_trigger','+限时触发'],['action_again','+再动']].forEach(([k,l])=>{
    const b=document.createElement('button'); b.className='xs'; b.textContent=l;
    b.onclick=()=>{ arr.push(makeDefaultStep(k)); dirty=true; bindStarToUi(); };
    btns.appendChild(b);
  });
  hd.appendChild(btns);
  const body = document.createElement('div');
  renderStepList(body, arr, depth, keyPrefix, '');
  box.append(hd, body);
  return box;
}

// ── 持续 / 特定牌触发器（核心入口，解决猫牌/狂剑联动！） ─────────────
function addTrigger(timing, filterName){
  const p = getPlan(curStar);
  const step = timing==='before_card' && filterName==='猫'
    ? Object.assign(makeDefaultStep('buff'), { buffId:15, amount:{ ...makeDefaultStep('buff').amount, base:10 } })
    : makeDefaultStep('buff');
  p.triggers.push({ timing: timing||'before_card', filterName: filterName||'', maxTriggers:0, durationTurns:0, threshold:1, passiveInDeck:false, steps:[step] });
  dirty=true; bindStarToUi();
}
function renderTriggers(p){
  const el = document.getElementById('triggersList'); el.innerHTML='';
  if (!p.triggers.length) {
    el.innerHTML='<div class="empty-hint">暂无持续/被动触发器。<br/>想做「持续：使用“猫”牌时，加10身法」？点上方绿色按钮 <b>+ 使用特定牌时</b> 即可一步搞定！</div>';
    return;
  }
  p.triggers.forEach((tr, idx)=>{
    const isCardT = ['before_card','after_card','enemy_before_card','enemy_after_card'].includes(tr.timing);
    const card = document.createElement('div'); card.className='trigger-card';
    const hd = document.createElement('div'); hd.className='step-head';
    const st = document.createElement('select');
    st.innerHTML = TRIG_TIMINGS.map(([v,l])=>`<option value="${v}" ${tr.timing===v?'selected':''}>${l}</option>`).join('');
    st.onchange = ()=>{ tr.timing=st.value; dirty=true; bindStarToUi(); };
    hd.appendChild(st);

    if (isCardT || tr.timing==='on_gain' || tr.timing==='enemy_on_gain') {
      const fl = document.createElement('input'); fl.type='text'; fl.style.width='145px';
      fl.placeholder = (tr.timing==='on_gain'||tr.timing==='enemy_on_gain') ? '如 buff:6 / anima|buff:3' : '关键词如：猫/狂剑/耗生命/耗尽灵气'; fl.value=tr.filterName||'';
      fl.onchange = ()=>{ tr.filterName=fl.value; dirty=true; };
      hd.append(document.createTextNode((tr.timing==='on_gain'||tr.timing==='enemy_on_gain')?'获得':'牌名含'), fl);
    }
    if (tr.timing==='on_def_loss') {
      const th = document.createElement('input'); th.type='number'; th.min=1; th.max=999; th.className='num-xs'; th.value=tr.threshold||1; th.title='每累计失去N防触发1次';
      th.onchange = ()=>{ tr.threshold=Math.max(1,+th.value||1); dirty=true; };
      hd.append(document.createTextNode('每失'), th, document.createTextNode('防'));
    }

    const du = document.createElement('input'); du.type='number'; du.min=0; du.max=99; du.className='num-xs'; du.value=tr.durationTurns||0; du.title='持续回合(0=本场)';
    du.onchange = ()=>{ tr.durationTurns=Math.max(0,+du.value||0); dirty=true; };
    const mx = document.createElement('input'); mx.type='number'; mx.min=0; mx.max=99; mx.className='num-xs'; mx.value=tr.maxTriggers||0; mx.title='0=不限次数';
    mx.onchange = ()=>{ tr.maxTriggers=Math.max(0,+mx.value||0); dirty=true; };
    const pv = document.createElement('label'); pv.className='inline'; pv.style.fontSize='12px';
    pv.innerHTML = `<input type="checkbox" ${tr.passiveInDeck?'checked':''}/> 被动`;
    pv.querySelector('input').onchange = e=>{ tr.passiveInDeck=e.target.checked; dirty=true; };

    const sp = document.createElement('div'); sp.className='spacer';
    const del = document.createElement('button'); del.className='xs danger'; del.textContent='删';
    del.onclick = ()=>{ p.triggers.splice(idx,1); dirty=true; bindStarToUi(); };
    hd.append(document.createTextNode('持续'), du, document.createTextNode('回·限'), mx, pv, sp, del);

    const addBar = document.createElement('div'); addBar.className='inline'; addBar.style.margin='6px 0';
    [['buff','+Buff'],['attack','+攻'],['def','+防'],['anima','+灵'],['heal','+血'],['direct_damage','+直伤'],['growth','+成长'],['jump_slot','+跳格'],['if','+IF']].forEach(([k,l])=>{
      const b=document.createElement('button'); b.className='xs'; b.textContent=l;
      b.onclick=()=>{ tr.steps.push(makeDefaultStep(k)); dirty=true; bindStarToUi(); };
      addBar.appendChild(b);
    });
    const body = document.createElement('div');
    renderStepList(body, tr.steps, 0, 'tr_'+idx, '');
    card.append(hd, addBar, body);
    el.appendChild(card);
  });
}

// ── 修改器 / 免耗 / 替换 / 虚弱破绽倍率 ────────────────────────────
function addModifier(kind, buffId){
  getPlan(curStar).modifiers.push({ targetKind:kind, buffId:buffId||16, filterName:'', bonus:1, maxTriggers:0, passiveInDeck:false });
  dirty=true; bindStarToUi();
}
function renderModifiers(p){
  const el=document.getElementById('modifiersList'); el.innerHTML='';
  if (!p.modifiers.length) { el.innerHTML='<div class="muted">暂无属性加成修改器（如「每次加体魄/气势时多加 1 点」）。</div>'; return; }
  p.modifiers.forEach((m,idx)=>{
    const d=document.createElement('div'); d.className='mod-card';
    const sk=document.createElement('select');
    sk.innerHTML=[['tipo','体魄'],['buff','指定Buff'],['def','防御'],['anima','灵气'],['max_hp','生命上限']].map(([v,l])=>`<option value="${v}" ${m.targetKind===v?'selected':''}>${l}</option>`).join('');
    sk.onchange=()=>{ m.targetKind=sk.value; dirty=true; bindStarToUi(); };
    d.append(document.createTextNode('每次加'), sk);
    if (m.targetKind==='buff') {
      const sb=document.createElement('select'); sb.style.maxWidth='145px'; sb.innerHTML=buildBuffOptionsHtml(m.buffId||16);
      sb.onchange=()=>{ m.buffId=+sb.value||16; dirty=true; };
      d.appendChild(sb);
    }
    const fl=document.createElement('input'); fl.type='text'; fl.style.width='110px'; fl.placeholder='限关键词(空=全部)'; fl.value=m.filterName||'';
    fl.onchange=()=>{ m.filterName=fl.value; dirty=true; };
    const bn=document.createElement('input'); bn.type='number'; bn.className='num-xs'; bn.value=m.bonus??1; bn.onchange=()=>{ m.bonus=+bn.value||1; dirty=true; };
    const pv=document.createElement('label'); pv.className='inline'; pv.style.fontSize='12px'; pv.innerHTML=`<input type="checkbox" ${m.passiveInDeck?'checked':''}/>被动`;
    pv.querySelector('input').onchange=e=>{ m.passiveInDeck=e.target.checked; dirty=true; };
    const del=document.createElement('button'); del.className='xs danger'; del.textContent='×'; del.onclick=()=>{ p.modifiers.splice(idx,1); dirty=true; bindStarToUi(); };
    d.append(document.createTextNode('多加'), bn, fl, pv, del);
    el.appendChild(d);
  });
}

function addCostWaive(target){
  getPlan(curStar).costWaives.push({ waiveTarget:target, condition:{ kind:'xianji', op:'>=', stat:'hp', buffId:6, threshold:1, textArg:'', negate:false } });
  dirty=true; bindStarToUi();
}
function renderCostWaives(p){
  const el=document.getElementById('costWaivesList'); el.innerHTML='';
  if (!p.costWaives.length) return;
  p.costWaives.forEach((cw,idx)=>{
    const d=document.createElement('div'); d.className='step-card kind-def';
    const hd=document.createElement('div'); hd.className='step-head';
    const st=document.createElement('select');
    st.innerHTML=[['anima','不消耗灵气'],['hp','不消耗生命'],['card_consume','不消耗/不耗尽此牌'],['all_costs','不耗灵气与生命']].map(([v,l])=>`<option value="${v}" ${cw.waiveTarget===v?'selected':''}>${l}</option>`).join('');
    st.onchange=()=>{ cw.waiveTarget=st.value; dirty=true; };
    const red = document.createElement('input'); red.type='text'; red.style.width='155px'; red.style.fontFamily='Consolas,monospace';
    red.placeholder='按量减耗公式(空=全免)'; red.value=(cw.reduceAmount && (cw.reduceAmount.formula || (cw.reduceAmount.base>0?String(cw.reduceAmount.base):'')))||'';
    red.onchange = ()=>{
      const v=red.value.trim();
      if (!v) cw.reduceAmount = null;
      else if (/^\d+$/.test(v)) cw.reduceAmount = { base:parseInt(v,10) };
      else cw.reduceAmount = { base:0, formula:v };
      dirty=true;
    };
    const del=document.createElement('button'); del.className='xs danger'; del.textContent='×'; del.onclick=()=>{ p.costWaives.splice(idx,1); dirty=true; bindStarToUi(); };
    hd.append(document.createTextNode('免/减耗：'), st, red, Object.assign(document.createElement('div'),{className:'spacer'}), del);
    d.append(hd, buildConditionRow(cw.condition));
    el.appendChild(d);
  });
}

function addReplace(srcKind, buffId){
  const step = makeDefaultStep(srcKind==='play_card'?'buff':'direct_damage');
  if (srcKind !== 'play_card') { step.amount.base=0; step.amount.scaleSource='last_delta'; }
  getPlan(curStar).replaces.push({ sourceKind:srcKind, sourceBuffId:buffId||2, filterName:'', mode:'replace', maxTriggers:0, passiveInDeck:false, steps:[step] });
  dirty=true; bindStarToUi();
}
function renderReplaces(p){
  const el=document.getElementById('replacesList'); el.innerHTML='';
  if (!p.replaces.length) return;
  p.replaces.forEach((r,idx)=>{
    const d=document.createElement('div'); d.className='replace-card';
    const hd=document.createElement('div'); hd.className='step-head';
    const ss=document.createElement('select');
    ss.innerHTML=[['def','获得防御时'],['buff','获得指定Buff时'],['debuff_any','受任意负面时'],['anima','获得灵气时'],['tipo','增加体魄时'],['heal','恢复生命时'],['max_hp','加生命上限时'],['play_card','打出指定牌时']].map(([v,l])=>`<option value="${v}" ${r.sourceKind===v?'selected':''}>${l}</option>`).join('');
    ss.onchange=()=>{ r.sourceKind=ss.value; dirty=true; bindStarToUi(); };
    hd.append(document.createTextNode('拦截'), ss);
    if (r.sourceKind==='buff') {
      const sb=document.createElement('select'); sb.style.maxWidth='140px'; sb.innerHTML=buildBuffOptionsHtml(r.sourceBuffId||2);
      sb.onchange=()=>{ r.sourceBuffId=+sb.value||2; dirty=true; };
      hd.appendChild(sb);
    }
    if (r.sourceKind==='play_card') {
      const fl=document.createElement('input'); fl.type='text'; fl.style.width='100px'; fl.placeholder='关键词'; fl.value=r.filterName||'';
      fl.onchange=()=>{ r.filterName=fl.value; dirty=true; };
      hd.appendChild(fl);
    }
    const md=document.createElement('select');
    md.innerHTML=`<option value="replace" ${r.mode!=='convert_extra'?'selected':''}>完全替换</option><option value="convert_extra" ${r.mode==='convert_extra'?'selected':''}>保留并额外触发</option>`;
    md.onchange=()=>{ r.mode=md.value; dirty=true; };
    const pv=document.createElement('label'); pv.className='inline'; pv.style.fontSize='11.5px'; pv.innerHTML=`<input type="checkbox" ${r.passiveInDeck?'checked':''}/>被动`;
    pv.querySelector('input').onchange=e=>{ r.passiveInDeck=e.target.checked; dirty=true; };
    const del=document.createElement('button'); del.className='xs danger'; del.textContent='×'; del.onclick=()=>{ p.replaces.splice(idx,1); dirty=true; bindStarToUi(); };
    hd.append(md, pv, Object.assign(document.createElement('div'),{className:'spacer'}), del);

    const ab=document.createElement('div'); ab.className='inline'; ab.style.margin='5px 0';
    [['buff','+Buff'],['attack','+攻'],['def','+防'],['direct_damage','+直伤'],['heal','+血']].forEach(([k,l])=>{
      const b=document.createElement('button'); b.className='xs'; b.textContent=l;
      b.onclick=()=>{
        const st = makeDefaultStep(k);
        if (r.sourceKind!=='play_card') { st.amount.base=0; st.amount.scaleSource='last_delta'; }
        r.steps.push(st); dirty=true; bindStarToUi();
      };
      ab.appendChild(b);
    });
    const body=document.createElement('div');
    renderStepList(body, r.steps, 0, 'rp_'+idx, '');
    d.append(hd, ab, body);
    el.appendChild(d);
  });
}

function addPotency(target, kind, pct){
  getPlan(curStar).potencies.push({ target, debuffKind:kind, deltaPct:pct, passiveInDeck:false });
  dirty=true; bindStarToUi();
}
function renderPotencies(p){
  const el=document.getElementById('potenciesList'); el.innerHTML='';
  if (!p.potencies.length) return;
  p.potencies.forEach((po,idx)=>{
    const d=document.createElement('div'); d.className='mod-card';
    const st=document.createElement('select'); st.innerHTML=`<option value="enemy" ${po.target==='enemy'?'selected':''}>敌方</option><option value="self" ${po.target==='self'?'selected':''}>自身</option>`; st.onchange=()=>{po.target=st.value;dirty=true;};
    const sk=document.createElement('select'); sk.innerHTML=`<option value="pozhan" ${po.debuffKind==='pozhan'?'selected':''}>破绽</option><option value="xuruo" ${po.debuffKind==='xuruo'?'selected':''}>虚弱</option>`; sk.onchange=()=>{po.debuffKind=sk.value;dirty=true;};
    const dp=document.createElement('input'); dp.type='number'; dp.className='num-xs'; dp.value=po.deltaPct||20; dp.onchange=()=>{po.deltaPct=+dp.value||0;dirty=true;};
    const pv=document.createElement('label'); pv.className='inline'; pv.style.fontSize='11.5px'; pv.innerHTML=`<input type="checkbox" ${po.passiveInDeck?'checked':''}/>被动`; pv.querySelector('input').onchange=e=>{po.passiveInDeck=e.target.checked;dirty=true;};
    const del=document.createElement('button'); del.className='xs danger'; del.textContent='×'; del.onclick=()=>{p.potencies.splice(idx,1);dirty=true;bindStarToUi();};
    d.append(st, sk, document.createTextNode('增减'), dp, document.createTextNode('%'), pv, del);
    el.appendChild(d);
  });
}

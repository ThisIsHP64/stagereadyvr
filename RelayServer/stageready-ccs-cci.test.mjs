import {test} from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import {makeServer,requestBody,demoRequestBody,extractCoaching,toUnityCoaching} from './stageready-live.mjs';
const transcript=fs.readFileSync(new URL('./sample-long-transcript.txt',import.meta.url),'utf8');
const token='development-test-token-123456789';
const good={durationSeconds:70,transcript:'We now consider energy management. That requires looking at our scheduling and use of rooms.',totalWords:16,hybridPaceSource:'live',hybridFillerSource:'live',hybridAudienceFacingSource:'live',hybridComposureSource:'live',hybridVolumeSource:'unavailable',averageWpm:100,wpmStdDev:5,fillerWordCount:1,eyeContactRatio:.7,headStability:.8,longPauseCount:0,longestPauseSeconds:0,averageVolumeDb:-80,gazeDriftCount:0,distractorsFired:0,distractorsRecoveredQuickly:0,scores:{overall:70,pace:70,fillerControl:90,eyeContact:70,volume:0,composure:80}};
const fixture={summary:'Clear examples and thoughtful safeguards.',strengths:['Specific examples of energy waste','Privacy tradeoffs explained'],recommendations:['Explain the funding plan'],conceptualContinuity:{score:76,evidence:'The dining hall transition weakens the connection.',suggestion:'Link the example back to building controls.'},curiosityClosure:{score:58,evidence:'The promise to explain funding was not fulfilled.',suggestion:'Explain who pays for the project.'}};

test('long transcript is included as demo data without fake live metrics',()=>{
  assert.ok(transcript.split(/\s+/).length>700);
  const p=demoRequestBody(transcript);
  const d=JSON.parse(p.input);
  assert.equal(d.demoTranscriptOnly,true);
  assert.equal(d.transcript,transcript);
  assert.equal(d.scores,undefined);
  assert.equal(p.text.format.schema.properties.conceptualContinuity.properties.score.type[0],'integer');
  assert.match(p.instructions,/Curiosity Closure Index/);
  assert.throws(()=>demoRequestBody('too short'));
});
test('existing live report retains Unity delivery scores and uses transcript analysis prompt',()=>{
  const p=requestBody(good);
  assert.equal(JSON.parse(p.input).scores.overall,70);
  assert.match(p.instructions,/never change or recalculate them/);
});
test('transcript metrics are typed fields and the coaching text is left alone',()=>{
  const x=toUnityCoaching(fixture);
  assert.equal(x.summary,fixture.summary);
  assert.deepEqual(x.recommendations,fixture.recommendations);
  assert.deepEqual(Object.keys(x.conceptualContinuity).sort(),['assessable','evidence','score','suggestion']);
  assert.equal(x.conceptualContinuity.score,76);
  assert.equal(x.conceptualContinuity.assessable,true);
  assert.equal(x.curiosityClosure.score,58);
  assert.equal(x.strengths.length,2);
});
test('unassessable or out-of-range metrics are sent as not assessable with score -1',()=>{
  let x=toUnityCoaching({...fixture,curiosityClosure:{score:null,evidence:'No assessable speaker-raised questions',suggestion:'No CCI change needed'}});
  assert.equal(x.curiosityClosure.assessable,false);
  assert.equal(x.curiosityClosure.score,-1);
  x=toUnityCoaching({...fixture,conceptualContinuity:{score:999,evidence:'bad',suggestion:'bad'}});
  assert.equal(x.conceptualContinuity.assessable,false);
  assert.equal(x.conceptualContinuity.score,-1);
  x=toUnityCoaching({...fixture,conceptualContinuity:undefined});
  assert.equal(x.conceptualContinuity.assessable,false);
});
test('unavailable delivery scores (-1) are accepted and sent as null',()=>{
  const report={...good,hybridComposureSource:'unavailable',scores:{...good.scores,composure:-1,volume:-1}};
  const d=JSON.parse(requestBody(report).input);
  assert.equal(d.scores.composure,null);
  assert.equal(d.composureAvailable,false);
  assert.throws(()=>requestBody({...good,scores:{...good.scores,pace:-5}}));
});
test('server returns valid original Unity response envelope plus advanced metrics',async()=>{
  const fetcher=async (url,opts)=>({ok:true,json:async()=>({status:'completed',output:[{type:'message',content:[{type:'output_text',text:JSON.stringify(fixture)}]}]})});
  const server=makeServer({token,openaiKey:'offline-test',assemblyKey:'offline-test',fetcher});
  await new Promise(r=>server.listen(0,'127.0.0.1',r));
  try{
    const r=await fetch(`http://127.0.0.1:${server.address().port}/coaching`,{method:'POST',headers:{Authorization:'Bearer '+token,'Content-Type':'application/json'},body:JSON.stringify(good)});
    assert.equal(r.status,200);
    const response=await r.json();
    assert.equal(response.status,'completed');
    assert.equal(response.transcriptMetrics.conceptualContinuity.score,76);
    assert.equal(response.transcriptMetrics.curiosityClosure.score,58);
    const parsed=extractCoaching(response);
    assert.equal(parsed.conceptualContinuity.score,76);
    assert.equal(parsed.curiosityClosure.assessable,true);
    assert.equal(parsed.summary,fixture.summary);
  }finally{await new Promise(r=>server.close(r));}
});

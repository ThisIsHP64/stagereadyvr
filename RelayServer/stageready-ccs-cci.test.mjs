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
test('coaching scores appear in the existing Unity summary and recommendations',()=>{
  const x=toUnityCoaching(fixture);
  assert.match(x.summary,/CCS \(Conceptual Continuity\): 76\/100/);
  assert.match(x.summary,/CCI \(Curiosity Closure\): 58\/100/);
  assert.equal(x.recommendations.length,3);
  assert.equal(x.conceptualContinuity.score,76);
  assert.equal(x.curiosityClosure.score,58);
  assert.equal(x.strengths.length,2);
});
test('unassessable CCI is N/A; out-of-range scores never appear',()=>{
  let x=toUnityCoaching({...fixture,curiosityClosure:{score:null,evidence:'No assessable speaker-raised questions/promises',suggestion:'No CCI change needed'}});
  assert.match(x.summary,/CCI \(Curiosity Closure\): N\/A/);
  assert.equal(x.recommendations.length,2);
  x=toUnityCoaching({...fixture,conceptualContinuity:{score:999,evidence:'bad',suggestion:'bad'}});
  assert.ok(!x.summary.includes('999'));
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
    assert.match(parsed.summary,/CCS.*76\/100/s);
    assert.match(parsed.summary,/CCI.*58\/100/s);
    assert.ok(parsed.recommendations.some(t=>t.startsWith('CCS:')));
  }finally{await new Promise(r=>server.close(r));}
});

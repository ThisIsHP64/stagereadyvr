// Run from RelayServer: node demo-metrics.mjs --mock (offline plumbing preview)
//                  or: node demo-metrics.mjs --live (actual OpenAI output; API key required)
// This is NOT a headset-session test; no delivery metrics are fabricated.
import fs from 'node:fs/promises';
import {fileURLToPath} from 'node:url';
import {dirname,resolve} from 'node:path';
import {demoRequestBody,extractCoaching,toUnityCoaching} from './stageready-live.mjs';
const dir=dirname(fileURLToPath(import.meta.url));
const transcript=await fs.readFile(resolve(dir,'sample-long-transcript.txt'),'utf8');
const words=transcript.trim().split(/\s+/).length;
const live=process.argv.includes('--live');
if(!live&&!process.argv.includes('--mock')){
  console.log('Choose --mock for offline demo or --live for a real OpenAI transcript-only analysis.');
  process.exit(2);
}
const payload=demoRequestBody(transcript);
let response;
if(live){
  const key=process.env.OPENAI_API_KEY;
  if(!key){console.error('OPENAI_API_KEY is not set in this terminal. Use PowerShell Read-Host -AsSecureString.');process.exit(2);}
  const res=await fetch('https://api.openai.com/v1/responses',{
    method:'POST',headers:{'Content-Type':'application/json',Authorization:'Bearer '+key},
    body:JSON.stringify(payload),signal:AbortSignal.timeout(90000)
  });
  if(!res.ok){console.error('OpenAI API returned HTTP '+res.status);process.exit(1);}
  response=await res.json();
} else {
  // Fixed fixture ONLY. Scores below are illustrative, not model-generated.
  const fixture={
    summary:'The campus-energy presentation provides useful examples and a generally clear structure, but does not resolve the promised funding question.',
    strengths:['Uses concrete library and laboratory examples.','Explains privacy safeguards and human oversight.'],
    recommendations:['Connect the dining-hall example more explicitly to the energy-control proposal.','Answer the funding question before the conclusion.'],
    conceptualContinuity:{score:76,evidence:'The dining-hall passage moves away from building controls before the connection is fully established.',suggestion:'Explain exactly how student feedback informs the building-energy decisions before introducing dining halls.'},
    curiosityClosure:{score:58,evidence:'The introduction promises to answer who pays for the upgrades, but the conclusion never gives an answer.',suggestion:'Give a concrete funding pathway or explicitly state that funding is an open decision.'}
  };
  response={status:'completed',output:[{type:'message',content:[{type:'output_text',text:JSON.stringify(fixture)}]}]};
}
const coaching=extractCoaching(response);
const output=toUnityCoaching(coaching);
console.log('\nSTAGEREADYVR TRANSCRIPT-ONLY '+(live?'REAL OPENAI RESULT':'MOCK PREVIEW, NOT ACTUAL AI SCORING'));
console.log('Sample words:',words,'| sample characters:',transcript.length);
console.log('\n'+output.summary+'\n');
for(const [label,m] of [['CCS (Conceptual Continuity)',output.conceptualContinuity],['CCI (Curiosity Closure)',output.curiosityClosure]])
  console.log(label+': '+(m.assessable?m.score+'/100':'N/A')+'\n  '+m.evidence+'\n  Try: '+m.suggestion);
console.log();
console.log('Strengths:');output.strengths.forEach(s=>console.log('  • '+s));
console.log('\nRecommendations:');
output.recommendations.forEach(s=>console.log('  • '+s));
console.log('\nNOTE: CCS/CCI are qualitative AI estimates, NOT validated comprehension measurements.');
console.log('No headset tracking or Unity delivery scores were evaluated in this sample test.');

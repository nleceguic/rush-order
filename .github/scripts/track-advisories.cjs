// Keeps one open issue per scan: refreshed while advisories remain, closed once there are none.
module.exports = async function trackAdvisories({ github, context, title, findings, summary, clean, report }) {
  const repo = { owner: context.repo.owner, repo: context.repo.repo };
  const today = new Date().toISOString().slice(0, 10);

  const open = (await github.paginate(github.rest.issues.listForRepo, { ...repo, state: 'open', per_page: 100 }))
    .filter((issue) => !issue.pull_request && issue.title === title)
    .sort((a, b) => a.number - b.number);
  const [tracking, ...duplicates] = open;
  for (const issue of duplicates) {
    await github.rest.issues.update({ ...repo, issue_number: issue.number, state: 'closed', state_reason: 'not_planned' });
  }

  if (findings === 0) {
    if (tracking) {
      await github.rest.issues.createComment({ ...repo, issue_number: tracking.number, body: `Scan on ${today}: ${clean}` });
      await github.rest.issues.update({ ...repo, issue_number: tracking.number, state: 'closed', state_reason: 'completed' });
    }
    return;
  }

  const body = [
    `Weekly scan on ${today}: ${summary}`,
    '',
    '```',
    // GitHub rejects issue bodies over 65,536 characters.
    report.slice(0, 60000),
    '```',
    '',
    `[Workflow run](${context.serverUrl}/${repo.owner}/${repo.repo}/actions/runs/${context.runId})`,
  ].join('\n');

  if (tracking) {
    await github.rest.issues.update({ ...repo, issue_number: tracking.number, body });
  } else {
    await github.rest.issues.create({ ...repo, title, body, labels: ['security', 'dependencies'] });
  }
};

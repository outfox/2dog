import { readFile, writeFile } from 'node:fs/promises'

async function get(url) {
  const response = await fetch(url, { signal: AbortSignal.timeout(15000) })
  if (!response.ok) throw new Error(`NuGet returned ${response.status} for ${url}`)
  return response
}

async function countDownloads() {
  const counts = new Map()
  const search = new URL('https://azuresearch-usnc.nuget.org/query?q=2dog&prerelease=true&semVerLevel=2.0.0&take=1000')
  for (let skip = 0; ; ) {
    search.searchParams.set('skip', skip)
    const { data, totalHits } = await (await get(search)).json()
    if (!data.length) throw new Error('Empty NuGet search page')
    for (const { id, owners, totalDownloads } of data) {
      if (/^2dog(?:\.|$)/i.test(id) && owners.some(owner => /^(outfox|thygrrr)$/i.test(owner))) {
        if (!Number.isSafeInteger(totalDownloads) || totalDownloads < 0) throw new Error(`Invalid downloads for ${id}`)
        counts.set(id.toLowerCase(), totalDownloads)
      }
    }
    skip += data.length
    if (skip >= totalHits) break
  }
  if (!counts.has('2dog')) throw new Error('NuGet search omitted the 2dog tool')

  // Fully unlisted IDs disappear from search. The gallery still reports their lifetime DownloadCount.
  const retired = ['2dog.cli', '2dog.osx-x64']
  for (const rid of ['browser-wasm', 'linux-x64', 'osx-arm64', 'win-x64']) {
    const id = `2dog.gdextension.${rid}`
    retired.push(id, `${id}.debug`, `${id}.release`)
    if (rid !== 'browser-wasm') retired.push(`${id}.editor`)
  }
  for (const id of retired.filter(id => !counts.has(id))) {
    const response = await get(`https://www.nuget.org/api/v2/FindPackagesById()?id='${id}'&semVerLevel=2.0.0&$top=1&$select=DownloadCount`)
    const count = (await response.text()).match(/<d:DownloadCount\b[^>]*>(\d+)<\/d:DownloadCount>/)
    if (!count) throw new Error(`Missing download count for ${id}`)
    counts.set(id, Number(count[1]))
  }
  const total = [...counts.values()].reduce((sum, downloads) => sum + downloads, 0)
  if (!Number.isSafeInteger(total) || total < 1) throw new Error('Invalid NuGet download total')
  return { total, packages: counts.size }
}

const destination = process.argv[2]
let result
try {
  result = await countDownloads()
} catch (error) {
  // VitePress copies the checked-in badge to dist before this refresh.
  const previous = JSON.parse(await readFile(destination, 'utf8'))
  console.warn(`Keeping the download badge at ${previous.message}: ${error.message}`)
}
if (result) {
  const badge = { schemaVersion: 1, label: 'NuGet downloads', message: result.total.toLocaleString('en-US'), color: 'blue' }
  await writeFile(destination, JSON.stringify(badge) + '\n')
  console.log(`${badge.message} downloads across ${result.packages} NuGet packages`)
}

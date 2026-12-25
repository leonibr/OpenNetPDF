const wordingTable = 'Harvest recommendation wording';
const recommendation = 'It gave the most crop for the least water per kilogram.';
const purchaseCondition = 'Buy cloth for the whole house only if 30% out-yields open in all three crops.';
export const recommendationColumns = ['Recommendation heading', 'Recommendation finding', 'Purchase condition'];

export async function createHarvestWording({createHiddenLookup}, applyTable) {
  await createHiddenLookup(wordingTable, [['Bay', ...recommendationColumns],
    ['Open bay', 'Retest without shade', recommendation, 'Keep the open bay only if it out-yields both shade treatments in all three crops.'],
    ['30% shade', 'Back the 30% cloth', recommendation, purchaseCondition],
    ['50% shade', 'Back the 50% cloth', recommendation, 'Buy cloth for the whole house only if 50% out-yields open in all three crops.']], applyTable);
}

export async function bindHarvestWording({bindLookupColumn}, firstColumn) {
  for (const [index, column] of recommendationColumns.entries())
    await bindLookupColumn(firstColumn + index, wordingTable, column, 'Bay');
}

export async function linkHarvestRecommendation(page, {dataField}) {
  const fields = [
    ['Back the 30% cloth', 'Back the 30% cloth', 'Retest the treatments'],
    [/^It gave the most crop/, recommendation, 'No bay alone led on both crop weight and water efficiency.'],
    [/^Each treatment had one bay/, purchaseCondition, 'Wait to buy cloth until a treatment leads on both measures in repeat trials.']
  ];
  for (const [index, [name, phrase, otherwiseText]] of fields.entries()) {
    await page.locator('#nav-scroll').getByRole('button', {name, exact: true}).click();
    await dataField(phrase, {table: 'Greenhouse trial results', column: recommendationColumns[index], kind: 'extreme',
      extreme: {column: 'Harvest kg', direction: 'maximum',
        also: {column: 'Water L/kg', direction: 'minimum', otherwiseText}}});
  }
}

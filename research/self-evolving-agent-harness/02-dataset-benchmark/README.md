# 02 — Dataset and Benchmark

**Owner:** Abdullah — Dataset Lead

Store dataset specifications, permitted source inventories, synthetic examples, annotation guidance, ground-truth schemas, split manifests, and dataset cards here.

Required data splits:
- Development.
- Validation.
- Held-out Test.
- Regression/Safety Suite.

Required case coverage should be selected from the approved protocol and may include supported, insufficient, missing, and conflicting evidence; incorrect quotation or locator; source mismatch; and cases requiring abstention or human review.

Do not expose held-out examples, detailed labels, or item-level evaluation feedback to the optimizer. Record provenance, permissions, de-identification, and hashes.

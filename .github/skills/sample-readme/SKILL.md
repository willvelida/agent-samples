---
name: sample-readme
description: Writes or updates the README for a sample from its code, checks the steps, and updates the sample catalog. Use when a sample is added or changed, when a README is missing or outdated, or before publishing a sample.
---

# Sample README

## 1. Collect facts from the code

- Entry points, commands and ports
- Every setting the code reads. Search for `os.environ`, `getenv`, `process.env`, `IConfiguration`, `GetValue`, `GetSection` and options classes.
- Tool and package versions from project files
- Azure resources from Bicep, and roles they assign
- Models called, and what is billed while idle

## 2. Write from the template

Use [template.md](template.md). Keep its headings: the quality gate checks them. Remove **Deploy to Azure**, **Cost** and **Clean up** only if the sample creates no Azure resources and calls no paid service.

## 3. Compare settings

List settings in the code but not in the README, and in the README but not in the code. Both lists must end empty.

## 4. Follow your own steps

Copy the sample to a clean folder, and do only what the README says. Fix each step that needs knowledge it does not give. Do not run steps that change Azure or call paid models without approval; read them against the Bicep and scripts instead.

If the code is wrong, report it. Do not document a workaround.

## 5. Update the catalog

Add or update the row in the root `README.md`, and `CHANGELOG.md` if a reader would notice.

## Finish with

| Section | Checked by running, by reading, or not checked |
|---|---|

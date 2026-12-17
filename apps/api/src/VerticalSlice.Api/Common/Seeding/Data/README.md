# Seed data

`task-titles.txt` holds the titles of the todos the `seed` command makes: 8,573 real to-do items people wrote, such as "Finish qbr deck" or "Backup quickbooks". They come from Microsoft's **MS-LaTTE** dataset:

> *MS-LaTTE: A Dataset of Where and When To-do Tasks are Completed.* Microsoft Research, LREC 2022. <https://github.com/microsoft/MS-LaTTE> ([arXiv:2111.06902](https://arxiv.org/abs/2111.06902))

The dataset is © Microsoft Corporation, published under the MIT license ([MS-LaTTE-LICENSE.txt](MS-LaTTE-LICENSE.txt)) and the Community Data License Agreement – Permissive 2.0 ([MS-LaTTE-CDLA-Permissive-2.0.md](MS-LaTTE-CDLA-Permissive-2.0.md)). Both ask that their text ship with the data, so both are here.

Don't edit the titles by hand. [`apps/api/scripts/import-task-titles.sh`](../../../../../scripts/import-task-titles.sh) rebuilds the file from a pinned commit of the dataset. It keeps only the titles, each one once, and it leaves out three kinds of title:

- titles that are mostly someone's name, such as "call srikumar";
- titles the dataset's number masking left odd, such as "0 cucumbers";
- titles of fewer than 4 characters.

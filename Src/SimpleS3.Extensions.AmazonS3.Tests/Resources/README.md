# SigV4 test vectors

Seven of the eight cases in this directory come from the AWS Signature Version 4 Test Suite. They are test data only and are not shipped in any package.

- Source: AWS Signature Version 4 Test Suite, as mirrored in https://github.com/aws/aws-sdk-ruby
- Revision: bd48cba199239009d01efeeede387328c0c1442f
- Source path: `gems/aws-sigv4/spec/suite/`
- License: Apache-2.0. See [Licenses/Apache-2.0.txt](../../../Licenses/Apache-2.0.txt) and [THIRD-PARTY-NOTICES.txt](../../../THIRD-PARTY-NOTICES.txt).

The `.req`, `.creq` and `.sts` files are identical to the upstream files apart from line endings. Only the directory and file names were changed:

| Local                | Upstream                           |
|----------------------|------------------------------------|
| `get`                | `get-vanilla`                      |
| `get-query`          | `get-vanilla-empty-query-key`      |
| `get-query-order`    | `get-vanilla-query-order-key-case` |
| `get-query-reserved` | `get-vanilla-query-unreserved`     |
| `get-query-utf8`     | `get-vanilla-utf8-query`           |
| `get-reserved`       | `get-unreserved`                   |
| `get-utf8`           | `get-utf8`                         |

Upstream cases that do not apply to S3 or to a client were left out.

`get-query-casing` is authored locally and is not part of the suite. Its request file is named `get-query-casing.req.disabled`, so the tests do not run it.

The suite's NOTICE reads:

```
AWS Signature Version 4 Test Suite
Copyright 2016 Amazon.com, Inc. or its affiliates. All Rights Reserved.
```

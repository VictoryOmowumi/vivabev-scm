# Deploying to AWS

This guide puts VivaBev SCM on AWS as a public demo on a new account's Free plan. Expect about an hour the first
time; after that, every merge to `main` deploys itself.

```
GitHub Actions ──build──> Amazon ECR (the container image)
       │
       └──Systems Manager "run this"──> EC2 server: Caddy (HTTPS) → the app (API + React)
                                                   │
                                          Amazon RDS (SQL Server Express)
```

| Piece | What it does here |
| --- | --- |
| **EC2** (t3.micro, Amazon Linux 2023) | The server. Runs two containers: Caddy, which gets the HTTPS certificate, and the app |
| **RDS** (SQL Server Express, db.t3.micro) | The database, managed by AWS: patching and daily backups. Reachable only from the server |
| **ECR** | Stores the app's container image, built by GitHub Actions |
| **Systems Manager** | Runs the deploy on the server without SSH. Parameter Store holds the secrets |
| **IAM** | Two roles: the server pulls images and reads secrets; GitHub deploys. No AWS keys are stored anywhere |
| **Elastic IP + DuckDNS** | A fixed address, and a free domain name for it |

## Before you start

- **Check your account's plan and credits:** Billing and Cost Management → Credits. On the Free plan you can't be
  charged; the plan ends after six months or when the credits run out, whichever comes first.
- **Set a budget alert:** Billing and Cost Management → Budgets → Create budget → *Use a template* → **Zero spend
  budget**, with your email. It tells you if anything ever starts costing money.
- **Pick one region and use it for everything.** This guide uses **Europe (Stockholm), eu-north-1**, the one your
  console already shows. The region selector is at the top right.
- **What uses credits:** the EC2 server, the database, the public IP address, and a little storage. Nothing here
  uses a NAT gateway or load balancer, the usual surprise costs. After a few days, check Billing → Cost Explorer to
  see how fast credits are going.

## 1. Security groups (the firewall)

EC2 → Network & Security → **Security Groups** → Create security group, in the default VPC:

1. **`vivabev-web`**, for the server: inbound **HTTP (80)** and **HTTPS (443)** from `0.0.0.0/0` (anywhere).
   No SSH: you'll connect through Systems Manager instead.
2. **`vivabev-db`**, for the database: inbound **MS SQL (1433)**, source = the `vivabev-web` security group (start
   typing `sg-` and pick it). Only the server can reach the database.

## 2. The database (RDS)

RDS → **Create database**:

| Setting | Value |
| --- | --- |
| Creation method | Standard create |
| Engine | Microsoft SQL Server, **SQL Server Express Edition** |
| Templates | **Free tier** (or Sandbox, if that's what's offered) |
| DB instance identifier | `vivabev-db` |
| Master username | `vivabev_admin` |
| Credentials | **Self managed** (not Secrets Manager). Use letters, numbers and `-` `_` `!` `@` `%` only: `;` `'` `"` `=` `#` `$` or spaces can break the connection string |
| Instance class | **db.t3.micro** |
| Storage | 20 GiB, General Purpose SSD; **untick** storage autoscaling (it's on by default) |
| Compute resource | Don't connect to an EC2 compute resource |
| Public access | **No** |
| VPC security group | Choose existing: **`vivabev-db`** only (remove `default`) |
| Additional configuration | Backup retention 1 day; untick Performance Insights and Enhanced monitoring |

Creating it takes about 15 minutes. Then copy its **Endpoint** from the Connectivity & security tab: something like
`vivabev-db.abc123xyz.eu-north-1.rds.amazonaws.com`. You don't need to create the `VivaBev` database; the app
creates it on first start.

## 3. The image registry (ECR)

ECR → Private registry → **Create repository**: name **`vivabev-scm`**, everything else default.
Then open it → Lifecycle policy → Create rule: *Image count more than* **5** → expire. Old images get cleaned up.

## 4. The server's role (IAM)

IAM → Roles → **Create role** → Trusted entity: *AWS service*, use case **EC2** → attach:

- `AmazonSSMManagedInstanceCore`: lets Systems Manager run commands on it and gives you a browser terminal
- `AmazonEC2ContainerRegistryReadOnly`: lets it pull the image

Name it **`vivabev-ec2`** and create it. Then open it → Add permissions → **Create inline policy** → JSON, and
replace `ACCOUNT_ID` with your 12-digit account number (top right of the console):

```json
{
  "Version": "2012-10-17",
  "Statement": [{
    "Sid": "ReadVivaBevSettings",
    "Effect": "Allow",
    "Action": ["ssm:GetParameter", "ssm:GetParametersByPath"],
    "Resource": "arn:aws:ssm:eu-north-1:ACCOUNT_ID:parameter/vivabev/*"
  }]
}
```

Name it `read-vivabev-parameters`.

## 5. The server (EC2)

EC2 → **Launch instance**:

| Setting | Value |
| --- | --- |
| Name | `vivabev-web` |
| Image | **Amazon Linux 2023**, 64-bit (x86) |
| Instance type | **t3.micro** |
| Key pair | Proceed without a key pair |
| Network | Default VPC, auto-assign public IP **on**, existing security group **`vivabev-web`** |
| Storage | 20 GiB gp3 |
| Advanced details → IAM instance profile | **`vivabev-ec2`** |
| Advanced details → Metadata version | V2 only (the default) |
| Advanced details → User data | paste the contents of [`deploy/server-setup.sh`](../deploy/server-setup.sh) |

Launch it and copy its **Instance ID** (`i-…`). After a few minutes, check the setup worked:
select the instance → **Connect** → Session Manager → Connect, then run `docker compose version`.

## 6. A fixed address and a domain

1. EC2 → Network & Security → **Elastic IPs** → Allocate → then Actions → **Associate** with `vivabev-web`.
   The address now survives restarts.
2. Go to [duckdns.org](https://www.duckdns.org), sign in, add a subdomain such as **`vivabev-victory`**, and set its
   **current ip** to the Elastic IP. Your site will be `https://vivabev-victory.duckdns.org`.

Caddy gets the HTTPS certificate on the first deploy, which works only once the domain points at the server.

## 7. Settings and secrets (Parameter Store)

Systems Manager → Application tools → **Parameter Store** → Create parameter, once for each:

| Name | Type | Value |
| --- | --- | --- |
| `/vivabev/domain` | String | `vivabev-victory.duckdns.org` (no https://) |
| `/vivabev/app/ConnectionStrings__VivaBev` | SecureString | `Server=<endpoint>,1433;Database=VivaBev;User Id=vivabev_admin;Password=<password>;Encrypt=True;TrustServerCertificate=True` |
| `/vivabev/app/Copilot__Providers__0__ApiKey` | SecureString | your Gemini key (optional) |
| `/vivabev/app/Copilot__Providers__1__ApiKey` | SecureString | your Groq key (optional) |

Everything under `/vivabev/app/` reaches the app as a setting; `__` means a nested setting. To change a setting
later, edit the parameter and run the deploy again.

## 8. Let GitHub deploy (OIDC: no stored keys)

1. IAM → Identity providers → **Add provider** → OpenID Connect: provider URL
   `https://token.actions.githubusercontent.com`, audience `sts.amazonaws.com`.
2. IAM → Roles → **Create role** → *Web identity* → that provider, audience `sts.amazonaws.com`,
   GitHub organization **`VictoryOmowumi`**, repository **`vivabev-scm`**, branch **`main`**. Don't attach any
   policies yet; name it **`vivabev-github-deploy`** and create it.
3. **Fix the trust policy for GitHub's new name format.** Repositories created since 15 July 2026 identify
   themselves to AWS as `repo:<owner>@<owner ID>/<repo>@<repo ID>:…`, not `repo:<owner>/<repo>:…`, and the
   console wizard only writes the old form, so the deploy fails with *Not authorized to perform
   sts:AssumeRoleWithWebIdentity*. Open the role → Trust relationships → Edit trust policy, and make the
   condition accept both forms (69681146 is the owner's GitHub user ID, the number in your
   `…@users.noreply.github.com` commit email):

```json
      "Condition": {
        "StringEquals": { "token.actions.githubusercontent.com:aud": "sts.amazonaws.com" },
        "StringLike": {
          "token.actions.githubusercontent.com:sub": [
            "repo:VictoryOmowumi@69681146/vivabev-scm@*:ref:refs/heads/main",
            "repo:VictoryOmowumi/vivabev-scm:ref:refs/heads/main"
          ]
        }
      }
```

4. Open the role → Add permissions → Create inline policy → JSON (replace `ACCOUNT_ID` and `INSTANCE_ID`):

```json
{
  "Version": "2012-10-17",
  "Statement": [
    { "Sid": "EcrSignIn", "Effect": "Allow", "Action": "ecr:GetAuthorizationToken", "Resource": "*" },
    {
      "Sid": "PushImage",
      "Effect": "Allow",
      "Action": [
        "ecr:BatchCheckLayerAvailability", "ecr:BatchGetImage", "ecr:InitiateLayerUpload",
        "ecr:UploadLayerPart", "ecr:CompleteLayerUpload", "ecr:PutImage"
      ],
      "Resource": "arn:aws:ecr:eu-north-1:ACCOUNT_ID:repository/vivabev-scm"
    },
    {
      "Sid": "RunDeployOnServer",
      "Effect": "Allow",
      "Action": "ssm:SendCommand",
      "Resource": [
        "arn:aws:ec2:eu-north-1:ACCOUNT_ID:instance/INSTANCE_ID",
        "arn:aws:ssm:eu-north-1::document/AWS-RunShellScript"
      ]
    },
    { "Sid": "ReadDeployResult", "Effect": "Allow", "Action": "ssm:GetCommandInvocation", "Resource": "*" }
  ]
}
```

Name it `deploy-vivabev`, then copy the role's **ARN**.

5. On GitHub: repo → Settings → Secrets and variables → Actions → **Variables** tab → add:

| Variable | Value |
| --- | --- |
| `AWS_REGION` | `eu-north-1` |
| `AWS_DEPLOY_ROLE_ARN` | the role ARN |
| `ECR_REPOSITORY` | `vivabev-scm` |
| `EC2_INSTANCE_ID` | `i-…` |

6. Add the workflow. It lives in `deploy/github/` because workflow files are best added by you:

       Copy-Item deploy\github\deploy.yml .github\workflows\deploy.yml

   Commit it, push it and merge it to `main`.

## 9. First deploy

GitHub → Actions → **Deploy** → Run workflow (branch `main`). It builds the image, pushes it to ECR, and has the
server pull it and start it. The first run takes about 10 minutes: the app creates the database and seeds the demo
data. After that, every merge to `main` deploys automatically once CI passes.

Open `https://<your domain>` and sign in as any demo user (password `Demo@2026!`).

## When something's wrong

Connect to the server (EC2 → instance → Connect → **Session Manager**), then:

    cd /opt/vivabev
    sudo docker compose ps                 # are both containers up?
    sudo docker compose logs --tail 100 app
    sudo docker compose logs --tail 50 caddy

| You see | Usually means |
| --- | --- |
| App logs: *A network-related error… SQL Server* | `vivabev-db` doesn't allow 1433 from `vivabev-web`, or the endpoint is wrong |
| App logs: *Login failed for user* | the password in `ConnectionStrings__VivaBev` doesn't match the database's. A password change in RDS takes effect only once its status is back to Available. To test a login from the server: `sudo docker run --rm mcr.microsoft.com/mssql-tools /opt/mssql-tools/bin/sqlcmd -S <endpoint>,1433 -U vivabev_admin -P '<password>' -Q "SELECT SUSER_NAME()"` |
| Deploy job: *Not authorized to perform sts:AssumeRoleWithWebIdentity* | the deploy role's trust policy doesn't match GitHub's name for the run (step 8.3). CloudTrail → Event history → the failed `AssumeRoleWithWebIdentity` event shows the exact name as `userName` |
| Caddy logs: certificate errors | the domain doesn't point at the Elastic IP yet. Fix DuckDNS; Caddy retries by itself |
| Deploy job: *No parameters under /vivabev/app/* | the parameters are in another region, or misnamed |
| Deploy job: *AccessDenied* | a role is missing a permission from steps 4 or 8 |

To test the image on your own machine first (Docker Desktop): `docker build -t vivabev-scm .` from the repo root.

## Saving credits, and the end of the Free plan

- **Pause it:** stop the instance and the database when nobody needs the demo. RDS starts a stopped database again
  after 7 days. The Elastic IP still uses a little credit while the server is stopped.
- **Before the Free plan ends**, either upgrade to the Paid plan (remaining credits still apply) or move the app:
  the same container runs anywhere.
- **To remove everything:** delete the EC2 instance, release the Elastic IP, delete the RDS database (skip the
  final snapshot), the ECR repository, the parameters, and the two roles.

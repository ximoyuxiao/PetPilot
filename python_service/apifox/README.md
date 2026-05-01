# Apifox Local Test Setup

## 1) Start the service

```powershell
cd E:\code\PetPilot\python_service
.\start.ps1 --config .\config\app.yaml
```

## 2) Import API definition

In Apifox:
1. Create a new project.
2. Import OpenAPI file:
   - `E:\code\PetPilot\python_service\apifox\petpilot-python-service.openapi.json`

## 3) Import local environment variables

In Apifox:
1. Go to project settings / environment.
2. Import Postman environment file:
   - `E:\code\PetPilot\python_service\apifox\postman_environment.local.json`
3. Select environment `PetPilot Local`.

## 4) Quick smoke requests

- `GET {{base_url}}/health`
- `POST {{base_url}}/chat`
  - Body example file:
    - `E:\code\PetPilot\python_service\apifox\chat.request.sample.json`
  - Or import cURL snippets:
    - `E:\code\PetPilot\python_service\apifox\curl-requests.txt`

## 5) Suggested assertions

### /health
- status code = 200
- response json has `status`

### /chat
- status code = 200
- response json has `action`
- `action` in (`message`, `tool-call`, `error`)
